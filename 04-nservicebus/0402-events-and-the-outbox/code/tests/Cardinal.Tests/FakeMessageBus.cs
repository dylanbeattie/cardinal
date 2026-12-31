using Cardinal.Messages;
using Cardinal.Plumbing;
using NServiceBus.DelayedDelivery;
using NServiceBus.Extensibility;
using NServiceBus.Testing;

namespace Cardinal.Tests;

/// <summary>
/// Keeps messages instead of sending them. It pretends to be our own message bus, and NServiceBus.
/// </summary>
internal sealed class FakeMessageBus : IMessageBus, IMessageSession {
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

	public Task SendAsync<T>(T command, CancellationToken cancel = default) where T : ICommand {
		Keep(command);
		return Task.CompletedTask;
	}

	public Task PublishAsync<T>(T @event, CancellationToken cancel = default) where T : IEvent {
		Keep(@event);
		return Task.CompletedTask;
	}

	public Task Send(
		object message,
		SendOptions sendOptions,
		CancellationToken cancellationToken = default
	) {
		Keep(message, sendOptions);
		return Task.CompletedTask;
	}

	public Task Publish(
		object message,
		PublishOptions publishOptions,
		CancellationToken cancellationToken = default
	) {
		Keep(message);
		return Task.CompletedTask;
	}

	private void Keep(object message, SendOptions? options = null) {
		var list = options?.GetDeliveryDelay() is null ? Messages : Later;
		lock (list) list.Add(message);
	}

	// We don't use the rest of these.
	public Task Send<T>(
		Action<T> messageConstructor,
		SendOptions sendOptions,
		CancellationToken cancellationToken = default
	)
		=> throw new NotSupportedException();

	public Task Publish<T>(
		Action<T> messageConstructor,
		PublishOptions publishOptions,
		CancellationToken cancellationToken = default
	)
		=> throw new NotSupportedException();

	public Task Subscribe(
		Type eventType,
		SubscribeOptions subscribeOptions,
		CancellationToken cancellationToken = default
	)
		=> throw new NotSupportedException();

	public Task Unsubscribe(
		Type eventType,
		UnsubscribeOptions unsubscribeOptions,
		CancellationToken cancellationToken = default
	)
		=> throw new NotSupportedException();
}