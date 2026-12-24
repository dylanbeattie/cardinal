using Cardinal.Messages;
using NServiceBus.DelayedDelivery;
using NServiceBus.Extensibility;
using NServiceBus.Persistence;
using NServiceBus.Testing;
using NServiceBus.TransactionalSession;

namespace Cardinal.Tests;

/// <summary>Keeps messages instead of sending them, for controllers and workers.</summary>
internal sealed class FakeMessageBus : ITransactionalSession, IMessageSession {
	public List<object> Messages { get; } = [];

	/// <summary>Messages that wouldn't arrive for a while.</summary>
	public List<object> Later { get; } = [];

	public List<SendEmail> Emails => Messages.OfType<SendEmail>().ToList();

	/// <summary>Keeps the messages that a handler sent.</summary>
	public void KeepAll(TestableMessageHandlerContext context) {
		foreach (var sent in context.SentMessages) Keep(sent.Message, sent.Options);
		foreach (var published in context.PublishedMessages) Keep(published.Message);
		foreach (var reply in context.RepliedMessages) Keep(reply.Message);
	}

	public Task Send(object message, SendOptions options, CancellationToken cancel = default) {
		Keep(message, options);
		return Task.CompletedTask;
	}

	public Task Publish(object message, PublishOptions options, CancellationToken cancel = default) {
		Keep(message);
		return Task.CompletedTask;
	}

	private void Keep(object message, SendOptions? options = null) {
		var list = options?.GetDeliveryDelay() is null ? Messages : Later;
		lock (list) list.Add(message);
	}

	public Task Open(OpenSessionOptions options, CancellationToken cancel = default)
		=> Task.CompletedTask;

	public Task Commit(CancellationToken cancel = default) => Task.CompletedTask;

	public void Dispose() {}

	public ValueTask DisposeAsync() => ValueTask.CompletedTask;

	// We don't use the rest of these.
	public string SessionId => "test";

	public ISynchronizedStorageSession SynchronizedStorageSession
		=> throw new NotSupportedException();

	public Task Send<T>(Action<T> build, SendOptions options, CancellationToken cancel = default)
		=> throw new NotSupportedException();

	public Task Publish<T>(Action<T> build, PublishOptions options, CancellationToken cancel)
		=> throw new NotSupportedException();

	public Task Subscribe(Type type, SubscribeOptions options, CancellationToken cancel = default)
		=> throw new NotSupportedException();

	public Task Unsubscribe(Type type, UnsubscribeOptions options, CancellationToken cancel = default)
		=> throw new NotSupportedException();
}