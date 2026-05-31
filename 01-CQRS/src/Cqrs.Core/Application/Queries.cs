using Cqrs.Core.Bus;
using Cqrs.Core.Read;

namespace Cqrs.Core.Application;

// Queries: questions answered from the READ store only. They never touch the
// write model or its invariants. Their return types ARE the read models.

public sealed record ListTicketsQuery : IQuery<IReadOnlyList<TicketSummary>>;

public sealed record GetTicketQuery(Guid TicketId) : IQuery<TicketDetails?>;
