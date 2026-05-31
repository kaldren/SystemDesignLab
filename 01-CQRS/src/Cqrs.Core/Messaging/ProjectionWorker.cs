using Cqrs.Core.Read;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cqrs.Core.Messaging;

/// <summary>
/// The background consumer that keeps the read model eventually consistent.
/// In a real system this is a separate deployable: a consumer group reading from
/// Kafka, a worker draining a queue, a CDC pipeline. Here it is a single
/// BackgroundService draining the in-memory <see cref="ProjectionQueue"/>.
///
/// The optional per-event delay is the dial that makes eventual consistency
/// visible. Set it to 0 and async behaves nearly like sync; set it to 1500ms
/// and you can watch a closed ticket still show as "Open" in the list for a
/// moment after the command succeeded.
/// </summary>
public sealed class ProjectionWorker(
    ProjectionQueue queue,
    IProjection projection,
    IOptions<ProjectionOptions> options,
    ILogger<ProjectionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var lag = options.Value.SimulatedLagMs;
        logger.LogInformation("Projection worker started (simulated lag {Lag}ms).", lag);

        await foreach (var @event in queue.Reader.ReadAllAsync(stoppingToken))
        {
            if (lag > 0)
                await Task.Delay(lag, stoppingToken); // stand-in for network/replication lag

            await projection.ProjectAsync(@event, stoppingToken);
        }
    }
}
