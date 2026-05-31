using System.Diagnostics;
using Cqrs.Core;
using Cqrs.Core.Application;
using Cqrs.Core.Bus;
using Cqrs.Core.Messaging;
using Cqrs.Core.Write;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Cqrs.Tests;

/// <summary>
/// The most important tests in the POC. They make the central CQRS trade-off
/// executable: SYNCHRONOUS projection gives read-your-own-write; ASYNCHRONOUS
/// projection does not, and the read model catches up shortly after.
/// </summary>
public class ConsistencyTests
{
    private static ServiceProvider BuildProvider(ProjectionMode mode, int lagMs = 0)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddCqrs(o => { o.Mode = mode; o.SimulatedLagMs = lagMs; });
        return services.BuildServiceProvider();
    }

    private static async Task StartHostedServices(IServiceProvider provider)
    {
        foreach (var hosted in provider.GetServices<IHostedService>())
            await hosted.StartAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Synchronous_mode_guarantees_read_your_own_write()
    {
        var provider = BuildProvider(ProjectionMode.Synchronous);
        var commands = provider.GetRequiredService<ICommandBus>();
        var queries = provider.GetRequiredService<IQueryBus>();

        var id = await commands.SendAsync(new OpenTicketCommand("Sync ticket", "now"));

        // No waiting. The projection ran inline; the read store is already current.
        var details = await queries.AskAsync(new GetTicketQuery(id));
        Assert.NotNull(details);
        Assert.Equal("Sync ticket", details!.Title);
    }

    [Fact]
    public async Task Asynchronous_mode_shows_a_stale_read_immediately_after_the_write()
    {
        var provider = BuildProvider(ProjectionMode.Asynchronous, lagMs: 400);
        await StartHostedServices(provider);
        var commands = provider.GetRequiredService<ICommandBus>();
        var queries = provider.GetRequiredService<IQueryBus>();
        var writeStore = provider.GetRequiredService<IWriteStore>();

        var id = await commands.SendAsync(new OpenTicketCommand("Async ticket", "now"));

        // 1) The WRITE side is the source of truth — the data is durable NOW.
        Assert.NotNull(await writeStore.GetAsync(id));

        // 2) The READ side has not caught up yet. This is the consistency window.
        var staleRead = await queries.AskAsync(new GetTicketQuery(id));
        Assert.Null(staleRead);

        // 3) Give the background projection time to run, then it appears.
        var details = await Eventually(() => queries.AskAsync(new GetTicketQuery(id)));
        Assert.NotNull(details);
        Assert.Equal("Async ticket", details!.Title);
    }

    [Fact]
    public async Task The_consistency_window_roughly_matches_the_configured_lag()
    {
        var provider = BuildProvider(ProjectionMode.Asynchronous, lagMs: 300);
        await StartHostedServices(provider);
        var commands = provider.GetRequiredService<ICommandBus>();
        var queries = provider.GetRequiredService<IQueryBus>();

        var sw = Stopwatch.StartNew();
        var id = await commands.SendAsync(new OpenTicketCommand("Timed", "now"));
        await Eventually(() => queries.AskAsync(new GetTicketQuery(id)));
        sw.Stop();

        // The read became consistent only after ~the lag elapsed.
        Assert.True(sw.ElapsedMilliseconds >= 250,
            $"Expected the read to lag ~300ms, but it appeared in {sw.ElapsedMilliseconds}ms.");
    }

    /// <summary>Polls until the read store catches up (or fails after a timeout).</summary>
    private static async Task<T?> Eventually<T>(Func<Task<T?>> read, int timeoutMs = 5000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            var value = await read();
            if (value is not null) return value;
            await Task.Delay(25);
        }
        return await read();
    }
}
