# CQRS, Explained by Watching It Lag

Most explanations of CQRS drown you in definitions. This one shows you the *one
moment* that makes it click: you save something, read it back immediately, and it
isn't there yet. That gap is the whole pattern. Let's earn it.

## The problem

In a normal CRUD app, one model does two jobs: it enforces business rules on writes
*and* gets reshaped for every screen on reads. That's fine until the jobs fight —
your entity bloats, your queries grow joins, and you can't make reads faster without
risking writes.

**CQRS** (Command Query Responsibility Segregation) splits them in two:

```mermaid
flowchart LR
    C[Commands<br/>change state] --> WM[Write model<br/>enforces rules] --> WS[(Write store<br/>source of truth)]
    WM -- domain events --> P[Projection] --> RS[(Read store<br/>denormalized views)]
    Q[Queries<br/>ask questions] --> RS
    style WM fill:#1f3a5f,color:#fff
    style RS fill:#1f5f3a,color:#fff
```

The write side owns **correctness**. The read side owns **speed**. Domain events
keep them in sync. Reads never touch the write model's joins — they hit pre-shaped
views, so they're trivial and scale on their own.

> Two things people get wrong: CQRS is *not* two databases (that's an option, not
> the definition), and adding a message bus is *not* CQRS. The defining move is
> **separate read and write models.**

## The choice that defines everything: when does the read side catch up?

This is where it gets interesting. You decide *when* the projection runs.

**Synchronous** — run it inline, before the write returns. Reads are always fresh:

```mermaid
sequenceDiagram
    autonumber
    actor U as User
    participant H as Handler
    participant WS as Write store
    participant Proj as Projection
    participant RS as Read store
    U->>H: close ticket
    H->>WS: save ✅
    H->>Proj: project NOW (inline)
    Proj->>RS: status = Closed
    H-->>U: done
    U->>RS: read immediately
    RS-->>U: Closed ✅ fresh
```

**Asynchronous** — drop the event on a queue and return instantly; a background
worker projects it *later*. Fast writes, but the read side serves **stale data**
until it catches up:

```mermaid
sequenceDiagram
    autonumber
    actor U as User
    participant H as Handler
    participant WS as Write store
    participant Q as Queue
    participant W as Worker (background)
    participant RS as Read store
    U->>H: close ticket
    H->>WS: save ✅
    H->>Q: enqueue event
    H-->>U: done ⚡ (returns now)
    rect rgb(95, 40, 40)
    U->>RS: read immediately
    RS-->>U: still OPEN ⚠️ STALE
    end
    W->>Q: dequeue (after lag)
    W->>RS: status = Closed
    rect rgb(30, 70, 45)
    U->>RS: read a few seconds later
    RS-->>U: Closed ✅ converged
    end
```

Same data. Same code. The *only* difference is which publisher you register. Here's
what `GET /tickets` returns over time after closing a ticket at t=0:

```mermaid
timeline
    title What a read returns after a write at t=0
    section Synchronous
        t=0ms : Closed (projected inline)
        t=500ms : Closed
    section Asynchronous
        t=0ms : OPEN (stale)
        t=2000ms : OPEN (stale)
        t=4500ms : Closed (worker caught up)
```

That red window is **eventual consistency** — the cost of CQRS at scale.

## The trade-off, in one table

| | Synchronous | Asynchronous |
|---|---|---|
| Read-your-own-write | ✅ guaranteed | ❌ stale during the window |
| Write latency | slower (projects too) | fast (just enqueue) |
| Read store lives | same process | anywhere (Kafka/queue between) |
| Use when | staleness unacceptable; modest scale | reads ≫ writes; slight staleness OK |

## So when do you actually use CQRS?

**Use it** when reads and writes genuinely diverge: different shapes, wildly
different load (reads ≫ writes), or a complex domain where query concerns pollute
your business rules. Think product catalogs, social feeds, dashboards, ledgers.

**Skip it** for simple symmetric CRUD — it's pure overhead. And if you can't
tolerate stale reads *and* can't design the UX around them, stay synchronous or
stay CRUD.

The mature move isn't "use CQRS." It's knowing that the write side is your truth,
the read side is a rebuildable cache, and **choosing how fresh that cache must be —
on purpose.**

---

The pattern is language-agnostic — the diagrams above hold whether you build it in
.NET, Java, Go, or Node. If you want to *feel* the red window instead of just
reading about it, build the smallest version you can: a write model, a denormalized
read view, an event in between, and a flag that flips the projection from inline to
background. Then save something, read it back immediately, and watch it lie to you
for a few seconds.

That flicker is the whole pattern. Once you've seen it, you'll never confuse "we
added a message bus" with "we do CQRS" again.
