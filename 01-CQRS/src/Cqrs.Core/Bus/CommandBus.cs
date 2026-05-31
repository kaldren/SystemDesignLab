using Microsoft.Extensions.DependencyInjection;

namespace Cqrs.Core.Bus;

/// <summary>
/// Sends a command to its single handler. This is the WRITE side entry point.
/// </summary>
public interface ICommandBus
{
    Task SendAsync(ICommand command, CancellationToken ct = default);
    Task<TResult> SendAsync<TResult>(ICommand<TResult> command, CancellationToken ct = default);
}

/// <summary>
/// A tiny, hand-rolled command bus. ~30 lines, zero magic.
///
/// HOW IT WORKS (this is the bit worth understanding):
///   1. The caller passes a command object, e.g. an OpenTicketCommand.
///   2. We take its CONCRETE type and build the closed handler interface type,
///      e.g. ICommandHandler&lt;OpenTicketCommand, Guid&gt;.
///   3. We ask the DI container for whatever is registered against that type.
///   4. We invoke HandleAsync on it.
///
/// `dynamic` is used purely to call HandleAsync without writing reflection
/// MethodInfo boilerplate. A production library (MediatR, Brighter) does the
/// same thing with cached compiled delegates — same idea, more plumbing.
///
/// This indirection is NOT what makes the system "CQRS". It is just message
/// dispatch. CQRS is the SEPARATE READ AND WRITE MODELS behind these buses.
/// </summary>
public sealed class CommandBus(IServiceProvider provider) : ICommandBus
{
    public Task SendAsync(ICommand command, CancellationToken ct = default)
    {
        var handlerType = typeof(ICommandHandler<>).MakeGenericType(command.GetType());
        dynamic handler = provider.GetRequiredService(handlerType);
        return handler.HandleAsync((dynamic)command, ct);
    }

    public Task<TResult> SendAsync<TResult>(ICommand<TResult> command, CancellationToken ct = default)
    {
        var handlerType = typeof(ICommandHandler<,>).MakeGenericType(command.GetType(), typeof(TResult));
        dynamic handler = provider.GetRequiredService(handlerType);
        return handler.HandleAsync((dynamic)command, ct);
    }
}
