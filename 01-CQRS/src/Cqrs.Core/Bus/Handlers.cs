namespace Cqrs.Core.Bus;

// ─────────────────────────────────────────────────────────────────────────────
// Handlers are where the actual work lives. Every command/query has EXACTLY ONE
// handler. That 1:1 mapping is the whole trick the bus relies on: given a
// message type, it can find the one class that knows how to process it.
//
// Notice there is no shared base "Service" class doing both reads and writes.
// The separation is enforced at the type level — a command handler can only
// receive commands, a query handler can only receive queries.
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>Handles a command that returns nothing.</summary>
public interface ICommandHandler<in TCommand> where TCommand : ICommand
{
    Task HandleAsync(TCommand command, CancellationToken ct = default);
}

/// <summary>Handles a command that returns a result.</summary>
public interface ICommandHandler<in TCommand, TResult> where TCommand : ICommand<TResult>
{
    Task<TResult> HandleAsync(TCommand command, CancellationToken ct = default);
}

/// <summary>Handles a query and returns its result.</summary>
public interface IQueryHandler<in TQuery, TResult> where TQuery : IQuery<TResult>
{
    Task<TResult> HandleAsync(TQuery query, CancellationToken ct = default);
}
