using Cqrs.Core.Domain;
using Xunit;

namespace Cqrs.Tests;

/// <summary>
/// The write model's whole job is protecting invariants. These tests pin those
/// rules. Notice they touch ONLY the aggregate — no database, no read model.
/// That isolation is a direct benefit of CQRS: business rules are testable in
/// pure memory, with no infrastructure.
/// </summary>
public class WriteModelInvariantTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public void Opening_a_ticket_requires_a_title()
    {
        var ex = Assert.Throws<DomainException>(() => Ticket.Open("  ", "desc", Now));
        Assert.Contains("title", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Opening_a_ticket_raises_a_TicketOpened_event()
    {
        var ticket = Ticket.Open("Printer broken", "It's on fire", Now);

        var events = ticket.DequeueEvents();

        var opened = Assert.IsType<TicketOpened>(Assert.Single(events));
        Assert.Equal(ticket.Id, opened.TicketId);
        Assert.Equal("Printer broken", opened.Title);
        Assert.Equal(TicketStatus.Open, ticket.Status);
    }

    [Fact]
    public void Cannot_close_a_ticket_without_a_resolution()
    {
        var ticket = Ticket.Open("X", "Y", Now);

        var ex = Assert.Throws<DomainException>(() => ticket.Close("", Now));
        Assert.Contains("resolution", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Cannot_assign_a_closed_ticket()
    {
        var ticket = Ticket.Open("X", "Y", Now);
        ticket.Close("Resolved", Now);

        Assert.Throws<DomainException>(() => ticket.Assign("alice", Now));
    }

    [Fact]
    public void Cannot_comment_on_a_closed_ticket()
    {
        var ticket = Ticket.Open("X", "Y", Now);
        ticket.Close("Resolved", Now);

        Assert.Throws<DomainException>(() => ticket.AddComment("bob", "hi", Now));
    }

    [Fact]
    public void Cannot_close_an_already_closed_ticket()
    {
        var ticket = Ticket.Open("X", "Y", Now);
        ticket.Close("Resolved", Now);

        Assert.Throws<DomainException>(() => ticket.Close("again", Now));
    }

    [Fact]
    public void DequeueEvents_clears_the_buffer()
    {
        var ticket = Ticket.Open("X", "Y", Now);

        Assert.Single(ticket.DequeueEvents());
        Assert.Empty(ticket.DequeueEvents()); // already drained
    }
}
