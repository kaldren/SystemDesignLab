using Cqrs.Core.Domain;

namespace Cqrs.Core.Messaging;

/// <summary>
/// The bridge from write side to read side. A command handler saves the
/// aggregate, then hands the resulting events here. WHAT happens next — inline
/// projection or a queue — is an implementation detail the handler never knows.
/// That ignorance is the design win: changing consistency model never touches
/// business logic.
/// </summary>
public interface IEventPublisher
{
    Task PublishAsync(IReadOnlyList<IDomainEvent> events, CancellationToken ct = default);
}
