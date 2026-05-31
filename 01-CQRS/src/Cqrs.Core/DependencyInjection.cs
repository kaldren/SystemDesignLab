using Cqrs.Core.Application;
using Cqrs.Core.Bus;
using Cqrs.Core.Messaging;
using Cqrs.Core.Read;
using Cqrs.Core.Write;
using Microsoft.Extensions.DependencyInjection;

namespace Cqrs.Core;

public static class DependencyInjection
{
    /// <summary>
    /// Wires up the whole CQRS pipeline. Read this method top to bottom and you
    /// have a map of the system: buses, both stores, the projection, and the
    /// event publisher chosen by <paramref name="configure"/>.
    /// </summary>
    public static IServiceCollection AddCqrs(
        this IServiceCollection services, Action<ProjectionOptions>? configure = null)
    {
        var options = new ProjectionOptions();
        configure?.Invoke(options);
        services.Configure<ProjectionOptions>(o =>
        {
            o.Mode = options.Mode;
            o.SimulatedLagMs = options.SimulatedLagMs;
        });

        services.AddSingleton(TimeProvider.System);

        // ── Buses ──────────────────────────────────────────────────────────
        services.AddSingleton<ICommandBus, CommandBus>();
        services.AddSingleton<IQueryBus, QueryBus>();

        // ── Stores: two separate models, registered separately ──────────────
        services.AddSingleton<IWriteStore, InMemoryWriteStore>();
        services.AddSingleton<IReadStore, InMemoryReadStore>();

        // ── Projection (events -> read views) ────────────────────────────────
        services.AddSingleton<IProjection, TicketProjection>();

        // ── Event publisher: the consistency model lives HERE ────────────────
        if (options.Mode == ProjectionMode.Synchronous)
        {
            services.AddSingleton<IEventPublisher, SynchronousEventPublisher>();
        }
        else
        {
            services.AddSingleton<ProjectionQueue>();
            services.AddSingleton<IEventPublisher, AsynchronousEventPublisher>();
            services.AddHostedService<ProjectionWorker>();
        }

        // ── Handlers (one per message) ───────────────────────────────────────
        services.AddTransient<ICommandHandler<OpenTicketCommand, Guid>, OpenTicketHandler>();
        services.AddTransient<ICommandHandler<AssignTicketCommand>, AssignTicketHandler>();
        services.AddTransient<ICommandHandler<CommentOnTicketCommand>, CommentOnTicketHandler>();
        services.AddTransient<ICommandHandler<CloseTicketCommand>, CloseTicketHandler>();

        services.AddTransient<IQueryHandler<ListTicketsQuery, IReadOnlyList<TicketSummary>>, ListTicketsHandler>();
        services.AddTransient<IQueryHandler<GetTicketQuery, TicketDetails?>, GetTicketHandler>();

        return services;
    }
}
