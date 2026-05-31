namespace Cqrs.Core.Domain;

// ─────────────────────────────────────────────────────────────────────────────
// Domain events are FACTS that have already happened on the write side. Past
// tense, immutable. The write model produces them; the read-side projection
// consumes them to keep its denormalized views up to date.
//
// They are the SEAM between the two models. The write side never calls the read
// side directly — it just announces "this happened" and walks away. That loose
// coupling is what later lets the read store live in a different process, a
// different database, or update on a delay (eventual consistency).
// ─────────────────────────────────────────────────────────────────────────────

public interface IDomainEvent
{
    Guid TicketId { get; }
    DateTimeOffset OccurredAt { get; }
}

public sealed record TicketOpened(
    Guid TicketId, string Title, string Description, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record TicketAssigned(
    Guid TicketId, string Assignee, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record CommentAdded(
    Guid TicketId, string Author, string Text, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record TicketClosed(
    Guid TicketId, string Resolution, DateTimeOffset OccurredAt) : IDomainEvent;
