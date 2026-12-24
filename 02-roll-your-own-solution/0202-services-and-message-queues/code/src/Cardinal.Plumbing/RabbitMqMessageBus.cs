using System.Text.Json;
using Cardinal.Messages;
using RabbitMQ.Client;

namespace Cardinal.Plumbing;

public class RabbitMqMessageBus(RabbitMqConnection connection) : IMessageBus {
	// With confirmations on, publishing doesn't finish until RabbitMQ says it has the message.
	private static readonly CreateChannelOptions options = new(
		publisherConfirmationsEnabled: true,
		publisherConfirmationTrackingEnabled: true
	);

	public async Task SendAsync<T>(T command, CancellationToken cancel = default) where T : ICommand {
		await using var channel = await connection.CreateChannelAsync(options, cancel);
		var queue = await Topology.DeclareCommandQueueAsync(channel, typeof(T), cancel);
		// RabbitMQ's default exchange, "", delivers to the queue with the same name as the routing key.
		await PublishAsync(channel, exchange: "", routingKey: queue, command, cancel);
	}

	public async Task PublishAsync<T>(T @event, CancellationToken cancel = default) where T : IEvent {
		await using var channel = await connection.CreateChannelAsync(options, cancel);
		var exchange = await Topology.DeclareEventExchangeAsync(channel, typeof(T), cancel);
		await PublishAsync(channel, exchange, routingKey: "", @event, cancel);
	}

	private static async Task PublishAsync<T>(
		IChannel channel,
		string exchange,
		string routingKey,
		T message,
		CancellationToken cancel
	) {
		var properties = new BasicProperties {
			MessageId = Guid.NewGuid().ToString(),
			Type = typeof(T).Name,
			ContentType = "application/json",
			Persistent = true
		};
		var body = JsonSerializer.SerializeToUtf8Bytes(message, JsonSerializerOptions.Web);
		await channel.BasicPublishAsync(
			exchange,
			routingKey,
			mandatory: false,
			properties,
			body,
			cancel
		);
	}
}
