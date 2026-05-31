using System.Net;
using System.Net.Http.Json;
using Cqrs.Core.Read;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Cqrs.Tests;

/// <summary>
/// Drives the actual minimal API over HTTP. Forces SYNCHRONOUS projection so the
/// flow is deterministic and read-your-own-write holds end to end.
/// </summary>
public class ApiEndToEndTests : IClassFixture<ApiEndToEndTests.SyncApiFactory>
{
    private readonly HttpClient _client;

    public ApiEndToEndTests(SyncApiFactory factory) => _client = factory.CreateClient();

    [Fact]
    public async Task Full_ticket_lifecycle_over_http()
    {
        // WRITE: open
        var open = await _client.PostAsJsonAsync("/tickets",
            new { title = "VPN down", description = "Remote team blocked" });
        open.EnsureSuccessStatusCode();
        var created = await open.Content.ReadFromJsonAsync<CreatedResponse>();
        var id = created!.Id;

        // WRITE: assign, comment, close
        (await _client.PostAsJsonAsync($"/tickets/{id}/assign", new { assignee = "alice" }))
            .EnsureSuccessStatusCode();
        (await _client.PostAsJsonAsync($"/tickets/{id}/comments", new { author = "alice", text = "Investigating" }))
            .EnsureSuccessStatusCode();
        (await _client.PostAsJsonAsync($"/tickets/{id}/close", new { resolution = "Restarted gateway" }))
            .EnsureSuccessStatusCode();

        // READ: the denormalized detail view reflects everything
        var details = await _client.GetFromJsonAsync<TicketDetails>($"/tickets/{id}");
        Assert.NotNull(details);
        Assert.Equal("Closed", details!.Status);
        Assert.Equal("alice", details.Assignee);
        Assert.Equal("Restarted gateway", details.Resolution);
        Assert.Single(details.Comments);

        // READ: the list view shows the precomputed comment count
        var list = await _client.GetFromJsonAsync<List<TicketSummary>>("/tickets");
        Assert.Contains(list!, s => s.Id == id && s.CommentCount == 1 && s.Status == "Closed");
    }

    [Fact]
    public async Task Violating_a_business_rule_returns_400()
    {
        var open = await _client.PostAsJsonAsync("/tickets",
            new { title = "Needs resolution", description = "x" });
        var id = (await open.Content.ReadFromJsonAsync<CreatedResponse>())!.Id;

        // Closing with an empty resolution breaks an invariant -> clean 400.
        var bad = await _client.PostAsJsonAsync($"/tickets/{id}/close", new { resolution = "" });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
    }

    private sealed record CreatedResponse(Guid Id);

    /// <summary>Boots the API with projection forced to Synchronous.</summary>
    public sealed class SyncApiFactory : WebApplicationFactory<Program>
    {
        protected override IHost CreateHost(IHostBuilder builder)
        {
            builder.ConfigureHostConfiguration(config =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Projection:Mode"] = "Synchronous",
                    ["Projection:SimulatedLagMs"] = "0",
                }));
            return base.CreateHost(builder);
        }
    }
}
