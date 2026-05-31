using Cqrs.Core.Bus;
using Cqrs.Core.Read;

namespace Cqrs.Core.Application;

// Query handlers are trivially simple — and that is the point. Because the
// projection already did the shaping and aggregation, reading is just "fetch the
// pre-built view". No joins, no mapping, no business rules. This is why the read
// side scales so well.

public sealed class ListTicketsHandler(IReadStore readStore)
    : IQueryHandler<ListTicketsQuery, IReadOnlyList<TicketSummary>>
{
    public Task<IReadOnlyList<TicketSummary>> HandleAsync(
        ListTicketsQuery query, CancellationToken ct = default)
        => readStore.GetSummariesAsync(ct);
}

public sealed class GetTicketHandler(IReadStore readStore)
    : IQueryHandler<GetTicketQuery, TicketDetails?>
{
    public Task<TicketDetails?> HandleAsync(GetTicketQuery query, CancellationToken ct = default)
        => readStore.GetDetailsAsync(query.TicketId, ct);
}
