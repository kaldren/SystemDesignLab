# CQRS Flows — Synchronous vs Asynchronous (Visual)

> The single picture to understand CQRS: **the write path and the read path are
> separate, and you choose *when* the read side catches up.** Synchronous closes
> the gap before the write returns. Asynchronous lets the gap exist — and serves
> **stale reads** until the projection catches up.

These diagrams are **Mermaid**. They render on GitHub directly. To get them into
**Lucidchart**: `File → Import → Mermaid`, then paste a single fenced block.
Every box maps to a real component from this POC (file paths noted).

---

## Legend

```mermaid
flowchart LR
    cmd[/Command = WRITE intent/]:::w
    qry[/Query = READ request/]:::r
    ws[(Write store<br/>source of truth)]:::w
    rs[(Read store<br/>rebuildable cache)]:::r
    classDef w fill:#1f3a5f,color:#fff,stroke:#9cc4ff
    classDef r fill:#1f5f3a,color:#fff,stroke:#9cffc4
```

- **Blue = write side** (correctness). **Green = read side** (speed).
- **Domain events** are the only thing crossing from write → read.
- The **projection** (`Read/TicketProjection.cs`) turns those events into the
  denormalized views the read store serves.

---

## 1. SYNCHRONOUS flow — strong consistency (`Mode = Synchronous`)

The projection runs **inline**, inside the command call. The write does not return
until the read store is already updated. A read immediately after a write is always
correct — **read-your-own-write is guaranteed**.

```mermaid
sequenceDiagram
    autonumber
    actor U as User
    participant API as Cqrs.Api
    participant CB as CommandBus
    participant H as CommandHandler
    participant WS as Write store
    participant Pub as SynchronousEventPublisher
    participant Proj as Projection
    participant RS as Read store
    participant QB as QueryBus

    Note over U,RS: WRITE — close a ticket
    U->>API: POST /tickets/{id}/close
    API->>CB: SendAsync(CloseTicketCommand)
    CB->>H: HandleAsync
    H->>WS: SaveAsync(ticket)  ✅ durable
    H->>Pub: PublishAsync(events)
    Pub->>Proj: ProjectAsync(TicketClosed)
    Proj->>RS: upsert view (status = Closed)
    Note right of RS: read store updated<br/>BEFORE the write returns
    Pub-->>H: done
    H-->>API: ok
    API-->>U: 204 No Content

    Note over U,RS: READ immediately after — already correct
    U->>API: GET /tickets
    API->>QB: AskAsync(ListTicketsQuery)
    QB->>RS: GetSummaries()
    RS-->>U: [ ticket: status = Closed ] ✅ fresh
```

**Cost of this guarantee:** the write path pays for view maintenance on every
command, and the read store must live in the same process/transaction. Great for
small–moderate scale and simple ops.

---

## 2. ASYNCHRONOUS flow — eventual consistency (`Mode = Asynchronous`)

The command returns the instant the write is durable. The event is dropped on a
**queue** and a **background worker** projects it *later* (after `SimulatedLagMs`).
In between, the read store still serves the **old** value — this is the
**consistency window**.

```mermaid
sequenceDiagram
    autonumber
    actor U as User
    participant API as Cqrs.Api
    participant CB as CommandBus
    participant H as CommandHandler
    participant WS as Write store
    participant Pub as AsynchronousEventPublisher
    participant Q as ProjectionQueue
    participant W as ProjectionWorker (background)
    participant Proj as Projection
    participant RS as Read store
    participant QB as QueryBus

    Note over U,RS: WRITE — close a ticket
    U->>API: POST /tickets/{id}/close
    API->>CB: SendAsync(CloseTicketCommand)
    CB->>H: HandleAsync
    H->>WS: SaveAsync(ticket)  ✅ durable
    H->>Pub: PublishAsync(events)
    Pub->>Q: enqueue(TicketClosed)
    Pub-->>H: returns immediately ⚡
    H-->>API: ok
    API-->>U: 204 No Content
    Note right of Q: event waiting in queue<br/>projection has NOT run yet

    rect rgb(95, 40, 40)
    Note over U,RS: ❌ CONSISTENCY WINDOW (stale reads)
    U->>API: GET /tickets  (right away)
    API->>QB: AskAsync(ListTicketsQuery)
    QB->>RS: GetSummaries()
    RS-->>U: [ ticket: status = OPEN ] ⚠️ STALE
    Note over U: user re-fetches... still stale...<br/>(repeat for ~SimulatedLagMs)
    end

    Note over W,RS: meanwhile, in the background
    W->>Q: dequeue(TicketClosed)
    W->>W: wait SimulatedLagMs (stands in for<br/>network / broker / replication lag)
    W->>Proj: ProjectAsync(TicketClosed)
    Proj->>RS: upsert view (status = Closed)
    Note right of RS: read store NOW consistent

    rect rgb(30, 70, 45)
    Note over U,RS: ✅ AFTER the window — converged
    U->>API: GET /tickets  (a few seconds later)
    API->>QB: AskAsync(ListTicketsQuery)
    QB->>RS: GetSummaries()
    RS-->>U: [ ticket: status = Closed ] ✅ fresh
    end
```

---

## 3. The timeline that makes it click

What `GET /tickets` returns over time, for a ticket closed at **t = 0**, with
`SimulatedLagMs = 4500`:

```mermaid
timeline
    title GET /tickets after closing a ticket at t=0
    section Synchronous (strong)
        t=0ms   : Closed  (already projected inline)
        t=50ms  : Closed
        t=500ms : Closed
    section Asynchronous (eventual)
        t=0ms    : OPEN  (stale - event still queued)
        t=1000ms : OPEN  (stale)
        t=3000ms : OPEN  (stale)
        t=4500ms : Closed (worker projected the event)
        t=5000ms : Closed (converged)
```

Same data, same code paths — **the only difference is which `IEventPublisher` is
registered** (`DependencyInjection.cs`). That swap *is* the trade-off.

---

## 4. Side-by-side: what each flow buys you

```mermaid
flowchart TB
    subgraph SYNC[SYNCHRONOUS - strong consistency]
        direction TB
        s1[Command] --> s2[Save write] --> s3[Project INLINE] --> s4[Return]
        s4 --> s5{{Read = always fresh}}:::good
        s3 -.->|write path waits on<br/>view maintenance| s6{{Slower writes<br/>same-process only}}:::bad
    end

    subgraph ASYNC[ASYNCHRONOUS - eventual consistency]
        direction TB
        a1[Command] --> a2[Save write] --> a3[Enqueue event] --> a4[Return ⚡]
        a4 --> a5{{Fast writes<br/>read store anywhere}}:::good
        a3 -.->|worker projects later| a6{{Stale reads<br/>during the window}}:::bad
    end

    classDef good fill:#1f5f3a,color:#fff
    classDef bad fill:#5f1f1f,color:#fff
```

| | Synchronous | Asynchronous |
|---|---|---|
| Read-your-own-write | ✅ guaranteed | ❌ stale during the window |
| Write latency | slower (does projection too) | fast (just enqueue) |
| Read store location | same process | anywhere (queue/broker between) |
| Projection failure | fails the write with it | isolated, retryable, but read lags |
| Real-world analog | same-transaction update / DB trigger | Kafka / RabbitMQ / outbox + consumer |
| Use when | staleness unacceptable; modest scale | reads ≫ writes; slight staleness OK |

---

## 5. The problems this picture explains

**What CQRS solves** (visible in both diagrams): reads never touch the write model
or its joins — they hit pre-shaped views, so the read side is simple and scales on
its own.

**What CQRS costs** (the red band in diagram 2): the **consistency window**. The
write succeeded, but the read world hasn't caught up. Designing for that window —
optimistic UI, read-your-writes routing, lag monitoring, or just choosing
synchronous mode — *is* the job. See `failure-scenarios.md` and `learnings.md`.

> **One line:** Synchronous trades write speed for always-fresh reads.
> Asynchronous trades fresh reads for write speed and scale. CQRS is the act of
> making that choice on purpose.
