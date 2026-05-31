using Cqrs.Core.Domain;
using Cqrs.Core.Read;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Cqrs.Tests;

/// <summary>
/// Verifies the projection produces correct denormalized views from events.
/// The headline assertion: CommentCount is maintained by the projection, so the
/// list query never counts at read time.
/// </summary>
public class ProjectionTests
{
    private static readonly DateTimeOffset T0 = DateTimeOffset.UtcNow;

    private static (TicketProjection projection, IReadStore store) Build()
    {
        var store = new InMemoryReadStore();
        var projection = new TicketProjection(store, NullLogger<TicketProjection>.Instance);
        return (projection, store);
    }

    [Fact]
    public async Task Replaying_the_event_stream_builds_the_expected_views()
    {
        var (projection, store) = Build();
        var id = Guid.NewGuid();

        await projection.ProjectAsync(new TicketOpened(id, "Login broken", "Cannot sign in", T0));
        await projection.ProjectAsync(new TicketAssigned(id, "alice", T0.AddMinutes(1)));
        await projection.ProjectAsync(new CommentAdded(id, "alice", "Looking into it", T0.AddMinutes(2)));
        await projection.ProjectAsync(new CommentAdded(id, "bob", "Me too", T0.AddMinutes(3)));
        await projection.ProjectAsync(new TicketClosed(id, "Reset auth cache", T0.AddMinutes(4)));

        var summary = await store.GetSummaryAsync(id);
        Assert.NotNull(summary);
        Assert.Equal("Login broken", summary!.Title);
        Assert.Equal(nameof(TicketStatus.Closed), summary.Status);
        Assert.Equal("alice", summary.Assignee);
        Assert.Equal(2, summary.CommentCount); // precomputed, no counting at query time

        var details = await store.GetDetailsAsync(id);
        Assert.NotNull(details);
        Assert.Equal("Reset auth cache", details!.Resolution);
        Assert.Equal(2, details.Comments.Count);
        Assert.Equal("Looking into it", details.Comments[0].Text);
    }

    [Fact]
    public async Task Projection_is_replayable_from_scratch()
    {
        // The read store is a cache: drop it, replay the same events, get the
        // same views. This is why losing the read store is survivable.
        var id = Guid.NewGuid();
        IReadOnlyList<IDomainEvent> stream =
        [
            new TicketOpened(id, "Disk full", "prod box", T0),
            new CommentAdded(id, "ops", "cleaning logs", T0.AddMinutes(1)),
        ];

        var (p1, s1) = Build();
        foreach (var e in stream) await p1.ProjectAsync(e);

        var (p2, s2) = Build();
        foreach (var e in stream) await p2.ProjectAsync(e);

        var a = await s1.GetSummaryAsync(id);
        var b = await s2.GetSummaryAsync(id);
        Assert.Equal(a, b); // records compare by value — identical rebuild
    }
}
