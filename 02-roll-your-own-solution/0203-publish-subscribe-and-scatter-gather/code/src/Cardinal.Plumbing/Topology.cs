using Cardinal.Messages;
using RabbitMQ.Client;

namespace Cardinal.Plumbing;

/// <summary>
/// The queues and exchanges we use, all named after the messages. Declaring one that already exists
/// does nothing, so senders and receivers both do it, and it doesn't matter which of them starts
/// first.
/// </summary>
internal static class Topology {
	/// <summary>A command has one queue, which every copy of its receiver shares.</summary>
	public static async Task<string> DeclareCommandQueueAsync(
		IChannel channel,
		Type command,
		CancellationToken cancel
	) {
		await channel.QueueDeclareAsync(
			command.Name,
			durable: true,
			exclusive: false,
			autoDelete: false,
			cancellationToken: cancel
		);
		return command.Name;
	}

	/// <summary>An event has an exchange, which copies it to the queue of every subscriber.</summary>
	public static async Task<string> DeclareEventExchangeAsync(
		IChannel channel,
		Type @event,
		CancellationToken cancel
	) {
		await channel.ExchangeDeclareAsync(
			@event.Name,
			ExchangeType.Fanout,
			durable: true,
			autoDelete: false,
			cancellationToken: cancel
		);
		return @event.Name;
	}

	/// <summary>Each subscriber has a queue of its own, bound to the event's exchange.</summary>
	public static async Task<string> DeclareSubscriberQueueAsync(
		IChannel channel,
		Type @event,
		string subscriber,
		CancellationToken cancel
	) {
		var exchange = await DeclareEventExchangeAsync(channel, @event, cancel);
		var queue = $"{subscriber}.{@event.Name}";
		await channel.QueueDeclareAsync(
			queue,
			durable: true,
			exclusive: false,
			autoDelete: false,
			cancellationToken: cancel
		);
		await channel.QueueBindAsync(queue, exchange, routingKey: "", cancellationToken: cancel);
		return queue;
	}
}
