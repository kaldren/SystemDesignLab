# Learnings — CQRS Support Tickets

The distilled takeaways from building this POC, what changes at 10× scale, how it maps to
real systems, and interview-style questions to test your understanding.

---

## 1. Key learnings

1. **CQRS is about separate *models*, not separate *databases*.** The defining move is using
   a write model shaped for invariants and a read model shaped for screens. Two databases is
   an *advanced option* (Level 3), not the definition. Most teams over-reach straight to two
   DBs and inherit the dual-write problem for no reason.

2. **A message bus is not CQRS.** Routing commands/queries through a dispatcher is code
   organization. You can have a bus without CQRS and CQRS without a bus. Don't conflate them.

3. **The read model is a cache; the write model is the truth.** This single framing answers
   most design questions: what's authoritative (write), what's rebuildable (read), what's safe
   to lose (read), what must never be lost (the events that feed the read).

4. **Eventual consistency is a *deliberate trade*, and it's tangible.** The POC's async mode
   shows the window: write succeeds, read lags, read catches up. You're trading
   read-your-own-write for write-path speed and read-store flexibility. Decide consciously.

5. **Projections must be replayable and idempotent.** If you can rebuild the read model from
   events, losing/corrupting it is survivable and schema changes become blue/green. This is
   one of CQRS's biggest operational wins.

6. **The dual-write problem is the trap.** "Save to DB" + "publish event" are two operations.
   Solve it with the **transactional outbox** or **CDC** — never naive dual writes.

7. **Complexity is the cost.** More moving parts, more failure modes (see failure-scenarios.md),
   more cognitive load. CQRS pays off when read/write needs genuinely diverge; otherwise it's
   architecture astronautics. *Start with CRUD; adopt CQRS when a real force demands it.*

---

## 2. What changes at 10× scale

The POC runs in one process with in-memory stores. Here's the migration path as load grows —
and crucially, **how little of the business code changes**:

| Concern | POC (now) | At 10× | Code impact |
|---------|-----------|--------|-------------|
| Write store | `InMemoryWriteStore` | Postgres via EF Core, with optimistic concurrency | Swap one class behind `IWriteStore` |
| Read store | `InMemoryReadStore` | Redis / read replica / Elasticsearch per view | Swap one class behind `IReadStore` |
| Event transport | in-proc `Channel` | Kafka / RabbitMQ / Service Bus | Swap `AsynchronousEventPublisher` + worker |
| Write→event durability | (same process) | **Transactional outbox** or CDC | New outbox table + relay; handler barely changes |
| Projection | single background worker | partitioned consumer group, N workers, by `TicketId` | Same projection logic, parallelized |
| Read scaling | n/a | replicate/cache the read store aggressively, independently of writes | infra, not code |
| Lag | `SimulatedLagMs` | real consumer lag, monitored against an SLO | observability stack |

The headline: because the consistency model lives behind `IEventPublisher` and the storage
behind `IWriteStore`/`IReadStore`, **the aggregate, handlers, commands, and queries are
untouched** by these scale changes. That insulation is the architectural payoff.

When you'd go further to **Event Sourcing (Level 4):** when you need a full audit trail,
temporal queries ("what did this ticket look like last Tuesday?"), or the ability to derive
*new* read models retroactively from history. The cost: every read model becomes a projection,
and you manage event schema evolution forever. Don't adopt it for "it sounds robust."

---

## 3. How this maps to real-world systems

- **E-commerce:** write side enforces "can't oversell stock"; read side serves a denormalized
  product catalog and order-history screens from a search index. Black-Friday reads scale
  independently of the order-write path.
- **Banking/ledgers:** writes are strongly consistent and audited; account-summary and
  statement views are projections (often event-sourced for the audit trail).
- **Social feeds:** the write is "user posted"; fan-out projections build each follower's
  precomputed timeline. Reads are massive and tolerate seconds of staleness — textbook async CQRS.
- **CI/observability dashboards:** writes are raw events; reads are rolled-up, denormalized
  aggregates. Nobody expects the dashboard to be strongly consistent to the millisecond.

The common thread: **read load and write load diverge, and slight read staleness is acceptable.**
When that's true, CQRS is a great fit. When it's not, it's overhead.

---

## 4. Interview-style questions

Test yourself. (Hints reference where in the POC the answer lives.)

1. **A teammate says "we added MediatR, so now we do CQRS." What's wrong with that statement?**
   *(Bus ≠ CQRS; the defining trait is separate read/write models.)*

2. **You write a record and immediately read it back, but it's missing. The code looks correct.
   What's the most likely architectural cause, and name three ways to handle it.**
   *(Eventual consistency / async projection; UX optimism, read-your-writes routing, sync mode,
   bounded-lag monitoring.)*

3. **Explain the dual-write problem and how the transactional outbox solves it.**
   *(Save + publish are two ops; a crash between them loses the event. Outbox writes the event
   in the same transaction as the data, a relay publishes it later.)*

4. **Why must a projection be idempotent, and what breaks if it isn't under a real broker?**
   *(At-least-once delivery → duplicates; non-idempotent projections double-count.)*

5. **Your read store gets wiped at 3am. How bad is it and why?**
   *(Survivable — it's a cache; rebuild by replaying events. The POC test proves replayability.)*

6. **When would you choose synchronous projection over asynchronous, despite the scaling cost?**
   *(When the domain can't tolerate stale reads and you can't design the UX around it; small/
   moderate scale where simplicity wins.)*

7. **When is CQRS the WRONG choice?**
   *(Simple symmetric CRUD; when eventual consistency is unacceptable and unavoidable; when the
   team can't absorb the operational complexity. Default to CRUD until a force demands CQRS.)*

8. **You need to add a brand-new dashboard screen with a different data shape. Walk through
   what you change — and what you DON'T touch.**
   *(Add a new read model + project into it; optionally rebuild from history. The write model,
   aggregate, and commands stay untouched — the core benefit.)*

---

## 5. The one-line summary to remember

> **CQRS = separate the model that *protects truth* (writes) from the model that *serves
> screens* (reads), and choose consciously how fresh the read side must be.**
