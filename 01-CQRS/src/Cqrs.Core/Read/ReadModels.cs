namespace Cqrs.Core.Read;

// ─────────────────────────────────────────────────────────────────────────────
// THE READ MODELS.
//
// These are shaped for SCREENS, not for business rules. They are flat,
// denormalized, and pre-computed. A TicketSummary already knows its
// CommentCount — there is no join, no aggregation at query time. The cost of
// computing it was paid once, by the projection, when the comment was added.
//
// Contrast with the write model (Ticket): that one enforces "can't close
// without a resolution". A read model would never do that — it has no behavior,
// only data ready to serialize straight to the client.
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>Row in a ticket list / grid. Denormalized for fast listing.</summary>
public sealed record TicketSummary(
    Guid Id,
    string Title,
    string Status,
    string? Assignee,
    int CommentCount,
    DateTimeOffset LastUpdated);

/// <summary>The full ticket detail screen. A different shape from the summary.</summary>
public sealed record TicketDetails(
    Guid Id,
    string Title,
    string Description,
    string Status,
    string? Assignee,
    string? Resolution,
    IReadOnlyList<CommentView> Comments,
    DateTimeOffset LastUpdated);

public sealed record CommentView(string Author, string Text, DateTimeOffset At);
