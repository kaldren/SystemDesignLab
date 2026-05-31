using Cqrs.Core.Domain;
using Microsoft.Extensions.Logging;

namespace Cqrs.Core.Read;

/// <summary>
/// A projection turns the write side's domain EVENTS into read-side VIEWS.
/// This is where denormalization happens: when a CommentAdded event arrives we
/// bump the summary's CommentCount, so the list query never has to count.
///
/// Crucially, a projection is REPLAYABLE and IDEMPOTENT-friendly: given the same
/// stream of events it always produces the same views. That is what makes it
/// safe to rebuild the read store from scratch (drop it, replay all events) —
/// the read side is a cache, the write side is the source of truth.
/// </summary>
public interface IProjection
{
    Task ProjectAsync(IDomainEvent @event, CancellationToken ct = default);
}

public sealed class TicketProjection(IReadStore readStore, ILogger<TicketProjection> logger) : IProjection
{
    public async Task ProjectAsync(IDomainEvent @event, CancellationToken ct = default)
    {
        switch (@event)
        {
            case TicketOpened e:
                await Upsert(e.TicketId, ct,
                    title: e.Title, description: e.Description,
                    status: nameof(TicketStatus.Open), at: e.OccurredAt);
                break;

            case TicketAssigned e:
                await Upsert(e.TicketId, ct,
                    assignee: e.Assignee, status: nameof(TicketStatus.Assigned), at: e.OccurredAt);
                break;

            case CommentAdded e:
                await Upsert(e.TicketId, ct,
                    addComment: new CommentView(e.Author, e.Text, e.OccurredAt), at: e.OccurredAt);
                break;

            case TicketClosed e:
                await Upsert(e.TicketId, ct,
                    resolution: e.Resolution, status: nameof(TicketStatus.Closed), at: e.OccurredAt);
                break;
        }

        logger.LogInformation("Projected {Event} for ticket {TicketId}",
            @event.GetType().Name, @event.TicketId);
    }

    /// <summary>
    /// Apply a delta to both the summary and the details view. We read the
    /// current view, mutate the relevant fields, and write it back — exactly how
    /// a real projection incrementally maintains denormalized state.
    /// </summary>
    private async Task Upsert(
        Guid id, CancellationToken ct,
        string? title = null, string? description = null, string? status = null,
        string? assignee = null, string? resolution = null,
        CommentView? addComment = null, DateTimeOffset at = default)
    {
        var details = await readStore.GetDetailsAsync(id, ct);
        var comments = details?.Comments.ToList() ?? [];
        if (addComment is not null) comments.Add(addComment);

        var newDetails = new TicketDetails(
            Id: id,
            Title: title ?? details?.Title ?? string.Empty,
            Description: description ?? details?.Description ?? string.Empty,
            Status: status ?? details?.Status ?? nameof(TicketStatus.Open),
            Assignee: assignee ?? details?.Assignee,
            Resolution: resolution ?? details?.Resolution,
            Comments: comments,
            LastUpdated: at == default ? (details?.LastUpdated ?? DateTimeOffset.UtcNow) : at);

        await readStore.UpsertDetailsAsync(newDetails, ct);

        await readStore.UpsertSummaryAsync(new TicketSummary(
            Id: id,
            Title: newDetails.Title,
            Status: newDetails.Status,
            Assignee: newDetails.Assignee,
            CommentCount: comments.Count,   // precomputed here, free at query time
            LastUpdated: newDetails.LastUpdated), ct);
    }
}
