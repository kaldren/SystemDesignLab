using Cqrs.Core.Bus;
using Cqrs.Core.Domain;
using Cqrs.Core.Messaging;
using Cqrs.Core.Write;

namespace Cqrs.Core.Application;

// ─────────────────────────────────────────────────────────────────────────────
// Every command handler follows the same three-beat rhythm:
//   1. LOAD or CREATE the aggregate from the write store.
//   2. INVOKE behavior on it (the aggregate enforces the rules and raises events).
//   3. SAVE it, then PUBLISH the events so the read side can catch up.
//
// The handler is thin on purpose. It orchestrates; it does not contain business
// rules. The rules live in the aggregate, the read shaping lives in the
// projection. This is the separation of concerns CQRS is really about.
// ─────────────────────────────────────────────────────────────────────────────

public sealed class OpenTicketHandler(
    IWriteStore writeStore, IEventPublisher publisher, TimeProvider clock)
    : ICommandHandler<OpenTicketCommand, Guid>
{
    public async Task<Guid> HandleAsync(OpenTicketCommand command, CancellationToken ct = default)
    {
        var ticket = Ticket.Open(command.Title, command.Description, clock.GetUtcNow());
        await writeStore.SaveAsync(ticket, ct);
        await publisher.PublishAsync(ticket.DequeueEvents(), ct);
        return ticket.Id;
    }
}

public sealed class AssignTicketHandler(
    IWriteStore writeStore, IEventPublisher publisher, TimeProvider clock)
    : ICommandHandler<AssignTicketCommand>
{
    public async Task HandleAsync(AssignTicketCommand command, CancellationToken ct = default)
    {
        var ticket = await Load(writeStore, command.TicketId, ct);
        ticket.Assign(command.Assignee, clock.GetUtcNow());
        await writeStore.SaveAsync(ticket, ct);
        await publisher.PublishAsync(ticket.DequeueEvents(), ct);
    }

    internal static async Task<Ticket> Load(IWriteStore store, Guid id, CancellationToken ct)
        => await store.GetAsync(id, ct)
           ?? throw new DomainException($"Ticket {id} does not exist.");
}

public sealed class CommentOnTicketHandler(
    IWriteStore writeStore, IEventPublisher publisher, TimeProvider clock)
    : ICommandHandler<CommentOnTicketCommand>
{
    public async Task HandleAsync(CommentOnTicketCommand command, CancellationToken ct = default)
    {
        var ticket = await AssignTicketHandler.Load(writeStore, command.TicketId, ct);
        ticket.AddComment(command.Author, command.Text, clock.GetUtcNow());
        await writeStore.SaveAsync(ticket, ct);
        await publisher.PublishAsync(ticket.DequeueEvents(), ct);
    }
}

public sealed class CloseTicketHandler(
    IWriteStore writeStore, IEventPublisher publisher, TimeProvider clock)
    : ICommandHandler<CloseTicketCommand>
{
    public async Task HandleAsync(CloseTicketCommand command, CancellationToken ct = default)
    {
        var ticket = await AssignTicketHandler.Load(writeStore, command.TicketId, ct);
        ticket.Close(command.Resolution, clock.GetUtcNow());
        await writeStore.SaveAsync(ticket, ct);
        await publisher.PublishAsync(ticket.DequeueEvents(), ct);
    }
}
