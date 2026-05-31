# Architecture — CQRS Support Tickets

This document explains *why* the POC is built the way it is: the responsibilities of
each component, the sequence of a write and a read, the trade-offs we accepted, and the
alternatives we rejected.

---

## 1. The two halves

The defining decision of CQRS is that **the write path and the read path use different
models**. Everything else follows from that.

```mermaid
flowchart TB
    Client([Client])

    subgraph WritePath[WRITE PATH]
        direction TB
        CB[ICommandBus] --> CHandler[Command Handler]
        CHandler --> Ticket[Ticket aggregate<br/>invariants live here]
        CHandler --> WStore[(IWriteStore<br/>source of truth)]
    end

    subgraph Sync[SYNC SEAM]
        direction TB
        Pub[IEventPublisher]
        Proj[Projection<br/>events to views]
    end

    subgraph ReadPath[READ PATH]
        direction TB
        QB[IQueryBus] --> QHandler[Query Handler]
        QHandler --> RStore[(IReadStore<br/>denormalized views)]
    end

    Client -- command --> CB
    Client -- query --> QB
    Ticket -. domain events .-> Pub
    Pub --> Proj
    Proj --> RStore
```

### Write side — owns correctness
- **`Ticket` aggregate** (`Domain/Ticket.cs`): a *rich* model. Every state change goes
  through a method that validates an invariant (e.g. "cannot close without a resolution")
  and then records a **past-tense domain event**. Setters are private — illegal states
  are unrepresentable.
- **`IWriteStore`**: the system of record, normalized. In this POC it's an in-memory
  dictionary; in production it's Postgres/SQL Server. The key property: it knows *nothing*
  about how data will be read.
- **Command handlers** (`Application/CommandHandlers.cs`): thin orchestrators following the
  same three-beat rhythm — **load → invoke behavior → save + publish events**. They contain
  no business rules (those are in the aggregate) and no read shaping (that's the projection).

### Read side — owns speed
- **Read models** (`Read/ReadModels.cs`): flat DTOs shaped per screen. `TicketSummary` (list
  row) and `TicketDetails` (detail page) are *different shapes* of the same ticket. A summary
  already knows its `CommentCount` — no counting at query time.
- **`IReadStore`**: holds the pre-computed views. A *rebuildable cache*, not a source of truth.
- **Query handlers** (`Application/QueryHandlers.cs`): trivially simple — "fetch the pre-built
  view." No joins, no mapping, no rules. That simplicity is *why the read side scales*.

### The sync seam — keeps them consistent
- **Domain events**: the only thing crossing from write to read. The write side announces
  "this happened" and walks away; it never calls the read side directly. That loose coupling
  is what later allows the read store to live in another process/DB.
- **Projection** (`Read/TicketProjection.cs`): consumes events and incrementally maintains the
  views. It is **replayable** — given the same event stream it always produces the same views.
  This is why losing the read store is survivable (drop it, replay, rebuild).
- **Event publisher** (`Messaging/`): the swappable component that decides *when* the
  projection runs. This is where the consistency model is chosen.

---

## 2. A write, step by step (`POST /tickets`)

```mermaid
sequenceDiagram
    participant Client
    participant Bus as CommandBus
    participant H as OpenTicketHandler
    participant Agg as Ticket
    participant WS as WriteStore
    participant Pub as EventPublisher

    Client->>Bus: SendAsync(OpenTicketCommand)
    Bus->>H: resolve handler & HandleAsync
    H->>Agg: Ticket.Open(title, desc)
    Agg-->>H: ticket (+ TicketOpened event buffered)
    H->>WS: SaveAsync(ticket)
    H->>Agg: DequeueEvents()
    H->>Pub: PublishAsync(events)
    Note over Pub: SYNC → project now<br/>ASYNC → enqueue & return
    H-->>Client: ticket id
```

## 3. A read, step by step (`GET /tickets`)

```mermaid
sequenceDiagram
    participant Client
    participant Bus as QueryBus
    participant H as ListTicketsHandler
    participant RS as ReadStore

    Client->>Bus: AskAsync(ListTicketsQuery)
    Bus->>H: resolve handler & HandleAsync
    H->>RS: GetSummariesAsync()
    RS-->>H: pre-computed summaries
    H-->>Client: summaries (no joins, no counting)
```

Notice the read path **never touches the write store or the aggregate**. That isolation is
the source of CQRS's read scalability.

---

## 4. The consistency toggle (the core teaching device)

The publisher is the *only* thing that changes between strong and eventual consistency. The
business logic is identical in both modes — that's the design win.

```mermaid
flowchart LR
    H[Command Handler] --> Pub{IEventPublisher}
    Pub -->|Synchronous| S[SynchronousEventPublisher<br/>projects INLINE]
    Pub -->|Asynchronous| A[AsynchronousEventPublisher<br/>enqueues & returns]
    S --> RS[(Read store updated<br/>before handler returns)]
    A --> Q[[ProjectionQueue]]
    Q --> W[ProjectionWorker<br/>background, with lag] --> RS2[(Read store updated<br/>moments later)]
```

| | **Synchronous (Level 2)** | **Asynchronous (Level 3)** |
|---|---|---|
| When projection runs | inline, in the command call | background, after the command returns |
| Read-your-own-write | ✅ guaranteed | ❌ window of staleness |
| Write-path latency | pays for view maintenance | fast (just enqueue) |
| Read store location | same process | anywhere (queue/broker between) |
| Failure blast radius | projection error fails the write | projection error is isolated, retryable |
| Real-world stand-in | DB trigger / same-transaction update | Kafka/RabbitMQ/outbox + consumer |

The `SimulatedLagMs` knob in async mode stands in for real network/replication/queue lag,
exaggerated so the consistency window is observable by a human.

---

## 5. The bus: deliberately NOT the point

`Bus/CommandBus.cs` and `QueryBus.cs` are ~30 lines each. They take a message, build the
closed generic handler type (`ICommandHandler<TCommand>`), resolve it from DI, and invoke it.

This is included because real CQRS codebases use a dispatcher (MediatR, Brighter, Wolverine)
and you should understand the mechanic. **But dispatch is not CQRS.** You could delete the
buses, call handlers directly, and still have CQRS — because the *separate read and write
models* would remain. Conversely, you could route a single shared CRUD model through a bus
and have *no* CQRS at all. Keep the two ideas separate in your head.

We hand-rolled it instead of using MediatR because (a) MediatR went to a paid commercial
license in 2024, and (b) seeing the dispatch logic is more instructive than hiding it.

---

## 6. Decisions & trade-offs we accepted

| Decision | Why | Trade-off accepted |
|----------|-----|--------------------|
| In-memory stores | Zero-setup `dotnet run`; the *pattern* is independent of storage tech | Doesn't exercise real DB/network failure modes (covered in failure-scenarios.md) |
| Two in-memory stores, not two databases | Demonstrates **model separation** and **sync lag** honestly without infra | Doesn't show cross-DB transactions / dual-write problem first-hand |
| Hand-rolled bus | Teaches the mechanic; no licensing | Less battle-tested than MediatR (pipeline behaviors, etc.) |
| Domain events, not event sourcing | Events as a *sync mechanism* is the 80% case and far simpler | No full audit log / time-travel (that's Level 4) |
| Incremental projection (read-modify-write) | Mirrors how real projections maintain state | Read-modify-write needs care under concurrency (single-reader worker here sidesteps it) |

---

## 7. Alternatives we rejected (and when you'd pick them)

- **Plain CRUD / no CQRS.** Correct choice for simple, symmetric read/write apps. We rejected
  it because then there'd be nothing to teach — but in real life this is your *default*.
- **CQRS-lite (Level 1, same DB, no separate read model).** A reasonable first step: separate
  handlers for organization, but reads still hit the normalized tables. We skipped it because
  it doesn't surface the eventual-consistency lesson.
- **Two physical databases now (Postgres + Redis).** More realistic, but the infra friction
  would distract from the pattern. The code is structured so swapping `InMemoryReadStore` for
  a Redis-backed one is a one-class change — see learnings.md "What changes at 10×".
- **Event Sourcing (Level 4).** Make the event log itself the source of truth and rebuild
  *everything* by replay. Powerful (audit, temporal queries) but a big complexity jump that
  would obscure the core CQRS idea. We use events only as a *sync mechanism*, not as storage.
