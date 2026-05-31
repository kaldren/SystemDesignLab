using Microsoft.Extensions.DependencyInjection;

namespace Cqrs.Core.Bus;

/// <summary>
/// Asks a query and gets data back. This is the READ side entry point.
/// Kept as a separate type from <see cref="ICommandBus"/> on purpose: the
/// asymmetry is the point. Reads and writes travel different roads.
/// </summary>
public interface IQueryBus
{
    Task<TResult> AskAsync<TResult>(IQuery<TResult> query, CancellationToken ct = default);
}

/// <summary>Hand-rolled query bus — mirror image of <see cref="CommandBus"/>.</summary>
public sealed class QueryBus(IServiceProvider provider) : IQueryBus
{
    public Task<TResult> AskAsync<TResult>(IQuery<TResult> query, CancellationToken ct = default)
    {
        var handlerType = typeof(IQueryHandler<,>).MakeGenericType(query.GetType(), typeof(TResult));
        dynamic handler = provider.GetRequiredService(handlerType);
        return handler.HandleAsync((dynamic)query, ct);
    }
}
