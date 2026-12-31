namespace Cardinal.Plumbing;

public static class RetryExtensions {
	/// <summary>How many more times we try to handle a message, after the first.</summary>
	public const int RETRIES = 2;

	extension(IMessageHandlerContext context) {
		/// <summary>
		/// If this try fails, there won't be another, so it's time to tell somebody. If we're shutting
		/// down, it doesn't count: RabbitMQ will give the message to somebody else.
		/// </summary>
		public bool IsLastTry
			=> !context.CancellationToken.IsCancellationRequested
				&& context.MessageHeaders.TryGetValue(Headers.DelayedRetries, out var retries)
				&& Int32.Parse(retries) >= RETRIES;
	}
}