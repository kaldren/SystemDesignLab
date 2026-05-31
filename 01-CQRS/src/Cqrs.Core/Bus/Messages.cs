namespace Cqrs.Core.Bus;

// ─────────────────────────────────────────────────────────────────────────────
// The vocabulary of CQRS.
//
// A COMMAND expresses INTENT to change state. It is imperative ("OpenTicket",
// "CloseTicket"). It may succeed or fail (an invariant rejects it), and it may
// return a small result (e.g. the id of the thing just created) — but its
// PURPOSE is the side effect, never the data.
//
// A QUERY asks a QUESTION. It is a request for data, always returns something,
// and must NEVER change state. This is the half of "Command Query Separation"
// that lets us reason about, cache, and scale reads independently.
//
// These are deliberately marker interfaces (no members). They exist so the bus
// can connect a message to exactly one handler at runtime, and so the type
// system stops you from, say, sending a query through the command bus.
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>A command with no return value. Its job is the side effect.</summary>
public interface ICommand;

/// <summary>A command that returns a small result (e.g. the new entity's id).</summary>
public interface ICommand<TResult>;

/// <summary>A read request. Returns data, never mutates state.</summary>
public interface IQuery<TResult>;
