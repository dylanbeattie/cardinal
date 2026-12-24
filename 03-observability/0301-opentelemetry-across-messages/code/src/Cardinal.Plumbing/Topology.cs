using RabbitMQ.Client;

namespace Cardinal.Plumbing;

/// <summary>
/// The queues and exchanges we use, all named after the messages. Declaring one that already exists
/// does nothing, so senders and receivers both do it, and it doesn't matter which of them starts
/// first.
/// </summary>
internal static class Topology {
	/// <summary>The exchange, and the queue, for messages that nobody could handle.</summary>
	public const string DEAD_LETTERS = "DeadLetters";

	private static readonly Dictionary<string, object?> queueArguments = new() {
		["x-queue-type"] = "quorum",
		["x-delivery-limit"] = 3,
		["x-dead-letter-exchange"] = DEAD_LETTERS
	};

	/// <summary>A command has one queue, which every copy of its receiver shares.</summary>
	public static async Task<string> DeclareCommandQueueAsync(
		IChannel channel,
		string command,
		CancellationToken cancel
	) {
		await DeclareQueueAsync(channel, command, cancel);
		return command;
	}

	/// <summary>An event has an exchange, which copies it to the queue of every subscriber.</summary>
	public static async Task<string> DeclareEventExchangeAsync(
		IChannel channel,
		string @event,
		CancellationToken cancel
	) {
		await channel.ExchangeDeclareAsync(
			@event,
			ExchangeType.Fanout,
			durable: true,
			autoDelete: false,
			cancellationToken: cancel
		);
		return @event;
	}

	/// <summary>Each subscriber has a queue of its own, bound to the event's exchange.</summary>
	public static async Task<string> DeclareSubscriberQueueAsync(
		IChannel channel,
		string @event,
		string subscriber,
		CancellationToken cancel
	) {
		var exchange = await DeclareEventExchangeAsync(channel, @event, cancel);
		var queue = $"{subscriber}.{@event}";
		await DeclareQueueAsync(channel, queue, cancel);
		await channel.QueueBindAsync(queue, exchange, routingKey: "", cancellationToken: cancel);
		return queue;
	}

	private static async Task DeclareQueueAsync(
		IChannel channel,
		string queue,
		CancellationToken cancel
	) {
		// The dead letters need somewhere to go before there are any.
		await channel.ExchangeDeclareAsync(
			DEAD_LETTERS,
			ExchangeType.Fanout,
			durable: true,
			autoDelete: false,
			cancellationToken: cancel
		);
		await channel.QueueDeclareAsync(
			DEAD_LETTERS,
			durable: true,
			exclusive: false,
			autoDelete: false,
			cancellationToken: cancel
		);
		await channel.QueueBindAsync(
			DEAD_LETTERS,
			DEAD_LETTERS,
			routingKey: "",
			cancellationToken: cancel
		);

		await channel.QueueDeclareAsync(
			queue,
			durable: true,
			exclusive: false,
			autoDelete: false,
			queueArguments,
			cancellationToken: cancel
		);
	}
}