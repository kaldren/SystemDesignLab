using System.Collections.Concurrent;

namespace Cqrs.Core.Read;

/// <summary>
/// The read store holds the pre-computed views. In a real system this is often
/// a DIFFERENT technology from the write store — a read replica, Redis,
/// Elasticsearch, or a set of denormalized SQL tables. It is optimized purely
/// for fast reads and can be rebuilt at any time from the write side's events.
///
/// Two stores are exposed: summaries (the list) and details (the page). They are
/// maintained independently by the projection. Adding a brand-new screen later
/// means adding a new view + projecting into it — without touching the write model.
/// </summary>
public interface IReadStore
{
    Task<IReadOnlyList<TicketSummary>> GetSummariesAsync(CancellationToken ct = default);
    Task<TicketDetails?> GetDetailsAsync(Guid id, CancellationToken ct = default);

    // Used by the projection (write path of the read store), not by queries.
    Task UpsertSummaryAsync(TicketSummary summary, CancellationToken ct = default);
    Task UpsertDetailsAsync(TicketDetails details, CancellationToken ct = default);
    Task<TicketSummary?> GetSummaryAsync(Guid id, CancellationToken ct = default);
}

public sealed class InMemoryReadStore : IReadStore
{
    private readonly ConcurrentDictionary<Guid, TicketSummary> _summaries = new();
    private readonly ConcurrentDictionary<Guid, TicketDetails> _details = new();

    public Task<IReadOnlyList<TicketSummary>> GetSummariesAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<TicketSummary>>(
            _summaries.Values.OrderByDescending(s => s.LastUpdated).ToArray());

    public Task<TicketDetails?> GetDetailsAsync(Guid id, CancellationToken ct = default)
        => Task.FromResult(_details.GetValueOrDefault(id));

    public Task<TicketSummary?> GetSummaryAsync(Guid id, CancellationToken ct = default)
        => Task.FromResult(_summaries.GetValueOrDefault(id));

    public Task UpsertSummaryAsync(TicketSummary summary, CancellationToken ct = default)
    {
        _summaries[summary.Id] = summary;
        return Task.CompletedTask;
    }

    public Task UpsertDetailsAsync(TicketDetails details, CancellationToken ct = default)
    {
        _details[details.Id] = details;
        return Task.CompletedTask;
    }
}
