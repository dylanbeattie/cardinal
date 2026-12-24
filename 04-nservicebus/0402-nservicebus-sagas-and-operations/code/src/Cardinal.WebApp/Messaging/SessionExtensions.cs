using NServiceBus.TransactionalSession;

namespace Cardinal.WebApp.Messaging;

public static class SessionExtensions {
	/// <summary>
	/// Starts a transaction. Until we commit it, nothing's saved and nothing's sent.
	/// </summary>
	public static Task OpenAsync(this ITransactionalSession session, CancellationToken cancel)
		=> session.Open(new SqlPersistenceOpenSessionOptions {
			// The default is two seconds, and customers are waiting.
			CommitDelayIncrement = TimeSpan.FromMilliseconds(500)
		}, cancel);
}