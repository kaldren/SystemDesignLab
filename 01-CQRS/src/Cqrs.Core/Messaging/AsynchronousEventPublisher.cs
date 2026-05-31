using System.Threading.Channels;
using Cqrs.Core.Domain;

namespace Cqrs.Core.Messaging;

/// <summary>
/// An in-memory queue standing in for a real message broker (Kafka, RabbitMQ,
/// Azure Service Bus) or a database outbox. The async publisher writes events
/// here and returns immediately; the <see cref="ProjectionWorker"/> drains it
/// in the background. Registered as a singleton so both sides share one channel.
/// </summary>
public sealed class ProjectionQueue
{
    private readonly Channel<IDomainEvent> _channel =
        Channel.CreateUnbounded<IDomainEvent>(new UnboundedChannelOptions
        {
            SingleReader = true,   // one background worker drains it
            SingleWriter = false,  // many command handlers may publish
        });

    public ChannelWriter<IDomainEvent> Writer => _channel.Writer;
    public ChannelReader<IDomainEvent> Reader => _channel.Reader;
}

/// <summary>
/// EVENTUAL-CONSISTENCY publisher (spectrum Level 3). It does NOT project; it
/// just enqueues and returns. The read store updates "soon", out of band. This
/// is what real distributed CQRS looks like — and why a read immediately after
/// a write may be stale.
/// </summary>
public sealed class AsynchronousEventPublisher(ProjectionQueue queue) : IEventPublisher
{
    public async Task PublishAsync(IReadOnlyList<IDomainEvent> events, CancellationToken ct = default)
    {
        foreach (var @event in events)
            await queue.Writer.WriteAsync(@event, ct);
        // Return now. The projection has NOT run yet. This is the gap.
    }
}
