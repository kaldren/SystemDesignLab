using Cqrs.Core.Domain;
using Cqrs.Core.Read;

namespace Cqrs.Core.Messaging;

/// <summary>
/// STRONG-CONSISTENCY publisher (spectrum Level 2). Projects every event inline
/// before returning. When the command completes, the read store is already
/// up to date. The trade-off: the write path blocks on read-model maintenance,
/// and everything must share a process. Great for moderate scale and simple ops.
/// </summary>
public sealed class SynchronousEventPublisher(IProjection projection) : IEventPublisher
{
    public async Task PublishAsync(IReadOnlyList<IDomainEvent> events, CancellationToken ct = default)
    {
        foreach (var @event in events)
            await projection.ProjectAsync(@event, ct);
    }
}
