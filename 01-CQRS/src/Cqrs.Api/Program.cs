using Cqrs.Core;
using Cqrs.Core.Application;
using Cqrs.Core.Bus;
using Cqrs.Core.Domain;
using Cqrs.Core.Messaging;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

// Read the consistency model from configuration so you can flip between
// strong (Synchronous) and eventual (Asynchronous) without recompiling.
// See appsettings.json -> "Projection".
var projection = builder.Configuration.GetSection("Projection");
var mode = Enum.Parse<ProjectionMode>(projection["Mode"] ?? nameof(ProjectionMode.Synchronous));
var lagMs = int.TryParse(projection["SimulatedLagMs"], out var l) ? l : 0;

builder.Services.AddCqrs(o =>
{
    o.Mode = mode;
    o.SimulatedLagMs = lagMs;
});

var app = builder.Build();

// Turn a broken business rule (DomainException) into a clean 400 instead of a
// 500. Registered first so it wraps every endpoint below it.
app.Use(async (ctx, next) =>
{
    try { await next(); }
    catch (DomainException ex)
    {
        ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
        await ctx.Response.WriteAsJsonAsync(new { error = ex.Message });
    }
});

// ── Diagnostics: what consistency model am I running? ───────────────────────
app.MapGet("/", (IOptions<ProjectionOptions> opts) => Results.Ok(new
{
    poc = "CQRS — Support Tickets",
    projectionMode = opts.Value.Mode.ToString(),
    simulatedLagMs = opts.Value.SimulatedLagMs,
    hint = opts.Value.Mode == ProjectionMode.Asynchronous
        ? "Eventual consistency is ON. Close a ticket, immediately GET /tickets, and watch the list lag."
        : "Strong consistency. Reads always reflect the latest write.",
    endpoints = new[]
    {
        "POST /tickets            { title, description }",
        "POST /tickets/{id}/assign   { assignee }",
        "POST /tickets/{id}/comments { author, text }",
        "POST /tickets/{id}/close    { resolution }",
        "GET  /tickets",
        "GET  /tickets/{id}",
    },
}));

// ── WRITE side: commands go through the command bus ──────────────────────────
app.MapPost("/tickets", async (OpenTicketRequest req, ICommandBus bus) =>
{
    var id = await bus.SendAsync(new OpenTicketCommand(req.Title, req.Description));
    return Results.Created($"/tickets/{id}", new { id });
});

app.MapPost("/tickets/{id:guid}/assign", async (Guid id, AssignRequest req, ICommandBus bus) =>
{
    await bus.SendAsync(new AssignTicketCommand(id, req.Assignee));
    return Results.NoContent();
});

app.MapPost("/tickets/{id:guid}/comments", async (Guid id, CommentRequest req, ICommandBus bus) =>
{
    await bus.SendAsync(new CommentOnTicketCommand(id, req.Author, req.Text));
    return Results.NoContent();
});

app.MapPost("/tickets/{id:guid}/close", async (Guid id, CloseRequest req, ICommandBus bus) =>
{
    await bus.SendAsync(new CloseTicketCommand(id, req.Resolution));
    return Results.NoContent();
});

// ── READ side: queries go through the query bus, hit the read store only ─────
app.MapGet("/tickets", async (IQueryBus bus) =>
    Results.Ok(await bus.AskAsync(new ListTicketsQuery())));

app.MapGet("/tickets/{id:guid}", async (Guid id, IQueryBus bus) =>
{
    var details = await bus.AskAsync(new GetTicketQuery(id));
    return details is null ? Results.NotFound() : Results.Ok(details);
});

app.Run();

// Request DTOs (the API's own contract, separate from commands).
internal sealed record OpenTicketRequest(string Title, string Description);
internal sealed record AssignRequest(string Assignee);
internal sealed record CommentRequest(string Author, string Text);
internal sealed record CloseRequest(string Resolution);

// Exposed so the integration tests can spin up the app via WebApplicationFactory.
public partial class Program;
