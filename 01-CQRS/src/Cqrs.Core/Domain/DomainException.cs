namespace Cqrs.Core.Domain;

/// <summary>
/// Thrown when a command would violate a business invariant (e.g. assigning a
/// closed ticket). The write model's job is to make illegal states
/// unrepresentable — this exception is how it refuses bad commands.
/// </summary>
public sealed class DomainException(string message) : Exception(message);
