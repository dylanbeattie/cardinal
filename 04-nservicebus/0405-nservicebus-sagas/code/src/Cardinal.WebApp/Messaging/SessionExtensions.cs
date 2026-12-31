using NServiceBus.TransactionalSession;

namespace Cardinal.WebApp.Messaging;

public static class SessionExtensions {
	extension(ITransactionalSession session) {
		/// <summary>
		/// Starts a transaction. Until we commit it, nothing's saved and nothing's sent.
		/// </summary>
		public Task OpenAsync(CancellationToken cancel)
			=> session.Open(new SqlPersistenceOpenSessionOptions {
				// The default is two seconds, and customers are waiting.
				CommitDelayIncrement = TimeSpan.FromMilliseconds(500)
			}, cancel);
	}
}