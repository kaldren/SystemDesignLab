using Cqrs.Core.Bus;

namespace Cqrs.Core.Application;

// Commands: imperative, intent to change state. Named in the imperative mood.
// They carry only the data needed to make the decision — not view data.

public sealed record OpenTicketCommand(string Title, string Description) : ICommand<Guid>;

public sealed record AssignTicketCommand(Guid TicketId, string Assignee) : ICommand;

public sealed record CommentOnTicketCommand(Guid TicketId, string Author, string Text) : ICommand;

public sealed record CloseTicketCommand(Guid TicketId, string Resolution) : ICommand;
