namespace Cqrs.Core.Domain;

public enum TicketStatus { Open, Assigned, Closed }

public sealed record Comment(string Author, string Text, DateTimeOffset At);

/// <summary>
/// THE WRITE MODEL.
///
/// This is a rich domain aggregate, not a property bag. Its entire reason to
/// exist is to PROTECT INVARIANTS — the rules that must always hold no matter
/// what command arrives. Note what it does NOT do: it has no idea how a ticket
/// list is rendered, what columns a grid shows, or how to join in a customer's
/// avatar. Those are read concerns and live entirely on the other side.
///
/// Every state change goes through a method that (a) validates the rule, then
/// (b) records a past-tense domain event. State is mutated only via those
/// methods; setters are private. This is what keeps the model honest.
/// </summary>
public sealed class Ticket
{
    private readonly List<Comment> _comments = [];
    private readonly List<IDomainEvent> _pendingEvents = [];

    public Guid Id { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public TicketStatus Status { get; private set; }
    public string? Assignee { get; private set; }
    public string? Resolution { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public IReadOnlyList<Comment> Comments => _comments;

    private Ticket() { } // rehydration / factory only

    // ── Commands as behavior ────────────────────────────────────────────────

    public static Ticket Open(string title, string description, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new DomainException("A ticket must have a title.");

        var ticket = new Ticket
        {
            Id = Guid.NewGuid(),
            Title = title.Trim(),
            Description = description?.Trim() ?? string.Empty,
            Status = TicketStatus.Open,
            CreatedAt = now,
            UpdatedAt = now,
        };
        ticket.Raise(new TicketOpened(ticket.Id, ticket.Title, ticket.Description, now));
        return ticket;
    }

    public void Assign(string assignee, DateTimeOffset now)
    {
        if (Status == TicketStatus.Closed)
            throw new DomainException("Cannot assign a closed ticket.");
        if (string.IsNullOrWhiteSpace(assignee))
            throw new DomainException("Assignee is required.");

        Assignee = assignee.Trim();
        Status = TicketStatus.Assigned;
        Touch(now);
        Raise(new TicketAssigned(Id, Assignee, now));
    }

    public void AddComment(string author, string text, DateTimeOffset now)
    {
        if (Status == TicketStatus.Closed)
            throw new DomainException("Cannot comment on a closed ticket.");
        if (string.IsNullOrWhiteSpace(author) || string.IsNullOrWhiteSpace(text))
            throw new DomainException("Comment needs an author and text.");

        _comments.Add(new Comment(author.Trim(), text.Trim(), now));
        Touch(now);
        Raise(new CommentAdded(Id, author.Trim(), text.Trim(), now));
    }

    public void Close(string resolution, DateTimeOffset now)
    {
        if (Status == TicketStatus.Closed)
            throw new DomainException("Ticket is already closed.");
        if (string.IsNullOrWhiteSpace(resolution))
            throw new DomainException("A resolution is required to close a ticket.");

        Resolution = resolution.Trim();
        Status = TicketStatus.Closed;
        Touch(now);
        Raise(new TicketClosed(Id, Resolution, now));
    }

    // ── Event plumbing ────────────────────────────────────────────────────────

    private void Raise(IDomainEvent e) => _pendingEvents.Add(e);
    private void Touch(DateTimeOffset now) => UpdatedAt = now;

    /// <summary>
    /// Returns the events produced since the last call and clears the buffer.
    /// The command handler drains these after a successful save and hands them
    /// to the event publisher, which feeds the projection.
    /// </summary>
    public IReadOnlyList<IDomainEvent> DequeueEvents()
    {
        var events = _pendingEvents.ToArray();
        _pendingEvents.Clear();
        return events;
    }
}
