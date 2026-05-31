namespace Cqrs.Core.Messaging;

public enum ProjectionMode
{
    /// <summary>
    /// Level 2 on the CQRS spectrum. The projection runs inline, in the same
    /// call as the command, before the handler returns. Read-your-own-write is
    /// guaranteed — by the time SendAsync completes, the read store is current.
    /// Simple, but the write path now pays the cost of updating every view, and
    /// the read store cannot live in a separate process.
    /// </summary>
    Synchronous,

    /// <summary>
    /// Level 3. The command returns as soon as the write is durable; events are
    /// queued and the projection catches up shortly after. This is EVENTUAL
    /// CONSISTENCY. The write path is fast and the read store can be anything,
    /// anywhere — but there is a window where a read won't reflect a just-made
    /// write. The whole POC exists to let you SEE that window.
    /// </summary>
    Asynchronous,
}

public sealed class ProjectionOptions
{
    public ProjectionMode Mode { get; set; } = ProjectionMode.Synchronous;

    /// <summary>
    /// Artificial delay applied per event in async mode, to make the
    /// consistency window large enough to observe and reason about. Real lag
    /// comes from network hops, queue depth, and replication — this stands in
    /// for all of it.
    /// </summary>
    public int SimulatedLagMs { get; set; } = 0;
}
