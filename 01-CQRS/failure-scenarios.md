# Failure Scenarios — CQRS Support Tickets

CQRS introduces a moving part that CRUD does not have: **the gap between write and read**.
Most of its failure modes live in that gap. This document walks the realistic ones, what
the user *sees*, and how you'd mitigate them in a production system. The in-memory POC
hides some of these; they are flagged as such.

> Mental model: the **write store is the source of truth**; the **read store is a cache**.
> When in doubt, ask "what's authoritative?" The answer is almost always the write side.

---

## 1. Stale reads (the consistency window) — *expected, not a bug*

**Scenario.** In async mode, a user closes a ticket and the list still shows it as "Open"
for a moment.

**Why.** The command returned as soon as the write was durable; the projection hasn't run
yet. This POC reproduces it on purpose (`SimulatedLagMs`).

**Mitigations (choose per use case):**
- **Design the UX around it.** After a write, optimistically render the expected result from
  the command's own response instead of immediately re-querying the read store.
- **Read-your-own-writes routing.** Briefly route *that user's* reads to the write side (or a
  "freshest" replica) for a few seconds after they write.
- **Show it honestly.** "Saved — updating…" beats a UI that silently contradicts the user.
- **Bound the lag.** Alert if projection lag exceeds an SLO (e.g. > 2s). Lag you can't see is
  lag you can't trust.
- **Or just use synchronous mode** if the domain truly can't tolerate staleness.

---

## 2. Projection crashes / throws

**Scenario.** A bug or bad event makes `TicketProjection.ProjectAsync` throw.

- **Synchronous mode:** the exception propagates into the command → the **write also fails**.
  Blast radius is large (writes blocked) but you can't end up with a write that never reaches
  the read model — they fail together.
- **Asynchronous mode:** the write already succeeded. The worker loop must not die silently,
  or the read model **falls permanently behind**.

**Mitigations:**
- **Don't let the worker die.** Wrap per-event processing in try/catch; on failure, retry with
  backoff, then route to a **dead-letter queue** after N attempts. *(This POC's worker is
  intentionally minimal and does not yet do this — see "Hardening checklist".)*
- **Make projections idempotent** so a retry can't double-apply (e.g. don't blindly `count++`;
  recompute from the event's data, or track the last-applied event position).
- **Poison-event isolation:** one bad event must not block the whole stream behind it.

---

## 3. Lost events / write-read divergence (the dual-write problem)

**Scenario.** The handler saves the ticket, then the process crashes *before* publishing the
event. The write store has the ticket; the read store will never hear about it.

**Why.** "Save to DB" and "publish to queue" are **two separate operations**. Without a
shared transaction, a crash between them loses the event. This is the classic *dual-write
problem* and it's the #1 correctness trap in distributed CQRS.

**Mitigations:**
- **Transactional Outbox pattern.** In the *same DB transaction* as the write, insert the
  event into an `outbox` table. A separate relay reads the outbox and publishes to the broker,
  marking rows sent. The write and the "intent to publish" commit atomically — no lost events.
- **Change Data Capture (CDC).** Tail the write DB's transaction log (Debezium) and derive
  events from committed changes. The DB is the single source; nothing can be lost.
- **Periodic reconciliation.** A sweeper compares write vs read and re-emits missing events.
  A backstop, not a primary mechanism.

> The in-memory POC doesn't suffer this (no crash window between two stores in one process),
> which is exactly why this scenario is the **first thing to design for** when you move the
> read store to a real, separate datastore.

---

## 4. Duplicate events / out-of-order delivery

**Scenario.** A real broker (Kafka, SQS, Service Bus) gives you **at-least-once** delivery and,
across partitions, **no global ordering**. The projection may see the same event twice, or
`TicketClosed` before `TicketAssigned`.

**Mitigations:**
- **Idempotent projections** (see #2) so duplicates are harmless.
- **Per-aggregate ordering:** partition the queue by `TicketId` so all events for one ticket
  are processed in order by one consumer.
- **Version/sequence numbers** on events; the projection ignores anything it has already
  applied (`if incoming.Version <= view.Version: skip`).

---

## 5. Read store is wiped or corrupted

**Scenario.** The Redis/read-replica cache is flushed, or a projection bug wrote garbage.

**Why it's survivable.** The read store is a **cache**, not the truth. This is a feature.

**Mitigations:**
- **Rebuild by replay.** Re-run the projection over the event history (or re-derive from the
  write store). The POC test `Projection_is_replayable_from_scratch` proves this works.
- **Blue/green projections.** Build the new read model into a fresh store, then atomically
  switch reads over — zero-downtime schema changes for read models.

---

## 6. Write store unavailable

**Scenario.** The system-of-record DB is down.

**Effect.** Writes fail (correctly — you must not accept changes you can't persist). But the
read side, being a separate store, **keeps serving reads**. CQRS degrades gracefully:
read-only mode instead of total outage.

**Mitigations:** standard write-DB HA (replicas, failover). Surface a clear "changes
temporarily unavailable" state rather than 500s.

---

## 7. Projection falls behind under load (lag blowup)

**Scenario.** A burst of writes outpaces the single worker; the queue depth grows and the
read model is now minutes stale.

**Mitigations:**
- **Scale consumers** — partition by aggregate id and run N workers.
- **Backpressure / batching** — process events in batches to cut per-event overhead.
- **Monitor consumer lag** as a first-class SLO (Kafka consumer lag, queue depth).

---

## Hardening checklist (what this POC deliberately leaves out)

This is a *teaching* POC. Before anything like it goes to production, add:

- [ ] **Transactional outbox** (or CDC) to kill the dual-write problem (#3).
- [ ] **Retry + dead-letter + idempotency** in the projection worker (#2, #4).
- [ ] **Event versioning / ordering** guarantees (#4).
- [ ] **Lag monitoring + alerting** with an SLO (#1, #7).
- [ ] **Optimistic concurrency** on the write store (aggregate version) to handle concurrent
      commands on the same ticket.
- [ ] **Persistent stores** — the in-memory ones lose all state on restart.
