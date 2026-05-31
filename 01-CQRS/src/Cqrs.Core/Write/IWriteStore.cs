using System.Collections.Concurrent;
using Cqrs.Core.Domain;

namespace Cqrs.Core.Write;

/// <summary>
/// The write store persists the aggregate in its full, normalized form. In a
/// real system this is your system-of-record: Postgres, SQL Server, etc. It is
/// optimized for CONSISTENCY and CORRECTNESS, not for read performance.
/// </summary>
public interface IWriteStore
{
    Task<Ticket?> GetAsync(Guid id, CancellationToken ct = default);
    Task SaveAsync(Ticket ticket, CancellationToken ct = default);
}

/// <summary>
/// In-memory implementation. We store the live aggregate object. The key
/// teaching point is not the storage tech — it is that this side knows nothing
/// about how data will be READ. Swap this for EF Core + Postgres and nothing
/// else in the system changes.
/// </summary>
public sealed class InMemoryWriteStore : IWriteStore
{
    private readonly ConcurrentDictionary<Guid, Ticket> _tickets = new();

    public Task<Ticket?> GetAsync(Guid id, CancellationToken ct = default)
        => Task.FromResult(_tickets.GetValueOrDefault(id));

    public Task SaveAsync(Ticket ticket, CancellationToken ct = default)
    {
        _tickets[ticket.Id] = ticket;
        return Task.CompletedTask;
    }
}
