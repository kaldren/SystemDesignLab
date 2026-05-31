# POC 01 — CQRS (Command Query Responsibility Segregation)

> **One sentence:** Use a *different model to change data* (commands) than the one you use to *read data* (queries).

This POC teaches CQRS by building a small **support-ticket system** in .NET 10. You
can run it, watch the read side lag behind the write side, flip a switch to make
that lag disappear, and read the docs that explain *why* you'd choose each option.

- **[architecture.md](./architecture.md)** — the design, component-by-component, with sequence diagrams and trade-offs.
- **[failure-scenarios.md](./failure-scenarios.md)** — how this design breaks and how to mitigate it.
- **[learnings.md](./learnings.md)** — the takeaways, what changes at 10× scale, and interview questions.
- **[lucid.md](./lucid.md)** — the visual story: the concept's core flows and trade-offs as Mermaid diagrams (Lucidchart-importable).
- **[blog.md](./blog.md)** — a short, public-facing blog post explaining the concept with the key diagrams.

---

## 1. The concept

In a classic CRUD app, **one model does both jobs**: the same `Ticket` class validates
business rules on writes *and* gets reshaped for every screen on reads. That works
until the two jobs start fighting — the entity bloats, queries sprout joins, and
you can't optimize reads without risking writes.

CQRS splits the responsibilities:

```mermaid
flowchart LR
    subgraph Write[Write side - the source of truth]
        C[Commands<br/>OpenTicket, CloseTicket] --> CH[Command Handlers]
        CH --> AGG[Ticket aggregate<br/>enforces invariants]
        AGG --> WS[(Write store<br/>normalized)]
    end

    AGG -- domain events --> P[Projection]
    P --> RS[(Read store<br/>denormalized views)]

    subgraph Read[Read side - a rebuildable cache]
        Q[Queries<br/>ListTickets, GetTicket] --> QH[Query Handlers]
        QH --> RS
    end

    style Write fill:#1f3a5f,color:#fff
    style Read fill:#1f5f3a,color:#fff
```

The write side owns **correctness**. The read side owns **speed**. They are kept in
sync by **domain events** flowing through a **projection**.

## 2. What problem does it solve? (When to USE it)

Reach for CQRS when **reads and writes have genuinely different needs**:

| Force | How CQRS helps |
|-------|----------------|
| **Different shapes** — the write model is normalized/behavioral, screens want flat denormalized data | Read models are shaped per screen; no query-time joins |
| **Different load** — reads vastly outnumber writes | Scale/cache/replicate the read side independently of the write side |
| **Different consistency needs** — writes need strong rules, reads tolerate slight staleness | Make the trade-off *explicit* instead of paying for strong consistency everywhere |
| **Complex domain** — query concerns pollute the domain model | The aggregate stays focused purely on invariants |

## 3. When NOT to use it

- **Simple CRUD** where reads and writes are the same shape — CQRS is pure overhead.
- **Just because you use a mediator library.** Sending messages through a bus is *not*
  CQRS. CQRS is **separate read and write models**. (This POC has a bus *and* separate
  models — only the second part makes it CQRS.)
- **When eventual consistency is unacceptable** for your UX *and* you can't design around
  it. (You usually can — see [learnings.md](./learnings.md).)

## 4. The spectrum (the real mental model)

CQRS is not binary. This POC implements **Level 2 ↔ 3** and lets you toggle between them:

| Level | Read store | Sync | Consistency | This POC |
|------:|-----------|------|-------------|----------|
| 0 | (shared model) | — | strong | — |
| 1 | same DB, separate handlers | none | strong | — |
| **2** | **denormalized views** | **inline** | **strong** | ✅ `Mode=Synchronous` |
| **3** | **separate store** | **async queue** | **eventual** | ✅ `Mode=Asynchronous` |
| 4 | rebuilt from event log | replay | eventual | see learnings.md |

## 5. Run it

Requires the **.NET 10 SDK**.

```bash
# from 01-CQRS/
dotnet test                      # 14 tests: invariants, projection, BOTH consistency modes

dotnet run --project src/Cqrs.Api # starts http://localhost:5080
```

### See eventual consistency with your own eyes

The API ships configured for **eventual consistency** (`appsettings.json` →
`Projection.Mode = Asynchronous`, `SimulatedLagMs = 1500`):

```bash
# 1. Open a ticket — note the returned id
curl -s -X POST http://localhost:5080/tickets \
  -H "Content-Type: application/json" \
  -d '{"title":"VPN down","description":"team blocked"}'

# 2. IMMEDIATELY list tickets — the new one is NOT there yet  →  []
curl -s http://localhost:5080/tickets

# 3. Wait ~2 seconds, list again — now it appears
curl -s http://localhost:5080/tickets
```

That gap between step 2 and step 3 is **the consistency window** — the single most
important thing to internalize about distributed CQRS.

Now flip `Projection.Mode` to `Synchronous` in `appsettings.json`, restart, and repeat:
step 2 shows the ticket immediately. You traded write-path speed and store flexibility
for read-your-own-write. **That trade is the whole lesson.**

### Endpoints

| Verb | Route | Side | Body |
|------|-------|------|------|
| GET | `/` | — | diagnostics: current mode + lag |
| POST | `/tickets` | write | `{ title, description }` |
| POST | `/tickets/{id}/assign` | write | `{ assignee }` |
| POST | `/tickets/{id}/comments` | write | `{ author, text }` |
| POST | `/tickets/{id}/close` | write | `{ resolution }` |
| GET | `/tickets` | read | — (denormalized summaries) |
| GET | `/tickets/{id}` | read | — (denormalized details) |

## 6. Project layout

```
01-CQRS/
├── README.md                       ← this file (concept, run, layout)
├── architecture.md                 ← design, sequence diagrams, trade-offs
├── failure-scenarios.md            ← failure modes + mitigations
├── learnings.md                    ← takeaways, 10× scale, interview questions
├── lucid.md                        ← visual: sync vs async flows (Mermaid)
├── blog.md                         ← public-facing short blog post
├── src/
│   ├── Cqrs.Core/                  ← the pattern, no web concerns
│   │   ├── Bus/                    ← hand-rolled command & query buses (no magic)
│   │   ├── Domain/                 ← Ticket aggregate + domain events (WRITE model)
│   │   ├── Write/                  ← write store (source of truth)
│   │   ├── Read/                   ← read models, read store, projection
│   │   ├── Messaging/              ← sync vs async event publishers + worker
│   │   ├── Application/            ← commands, queries, their handlers
│   │   └── DependencyInjection.cs  ← the whole pipeline wired in one readable method
│   └── Cqrs.Api/                   ← minimal API exposing the two sides over HTTP
└── tests/Cqrs.Tests/               ← invariants, projection, consistency, end-to-end
```

> **Where to start reading the code:** `Cqrs.Core/DependencyInjection.cs` is the map.
> Then `Domain/Ticket.cs` (write model) → `Read/TicketProjection.cs` (the sync seam) →
> `Messaging/` (the consistency toggle).

## 7. Documentation requirements

Beyond the four standard POC docs, this POC adds two more. **Every POC in this repo
must include `lucid.md` and `blog.md`**, and each must do the following:

### `lucid.md` — the visual story
- Explains the concept **primarily through diagrams**, not prose. Use **Mermaid** so
  it renders on GitHub *and* imports straight into Lucidchart (`File → Import → Mermaid`).
- Must visualize the **core trade-off / flow** of the concept end to end — for CQRS,
  that's the **synchronous vs asynchronous** paths and the **stale-read window** in
  between (sequence diagrams + a timeline).
- Every box should map back to a real component in the code (note the file path).
- Goal: someone skims it and *immediately* understands what the pattern solves and costs.

### `blog.md` — the public-facing post
- A **short** (~600 words), self-contained blog post written **for a general public
  audience** — it must not assume the reader has seen this repo.
- Leads with an intuitive hook, **includes the key diagrams**, and ends with clear
  "when to use / when to skip" guidance.
- Language-agnostic in its lessons (the takeaway holds regardless of stack), even though
  the POC itself is .NET.
- Goal: publishable as-is (GitHub/Dev.to render Mermaid; export diagrams to images for
  platforms like Medium that don't).
