namespace Cardinal.Plumbing;

/// <summary>
/// Remembers which messages a program has handled. A program without a database doesn't have one.
/// </summary>
public interface IInbox {
	/// <summary>Handles a message, unless we've already handled one with the same ID.</summary>
	Task HandleOnceAsync(Guid messageId, Func<Task> handle, CancellationToken cancel);
}