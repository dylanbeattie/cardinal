using System.Text;
using Cardinal.Messages;
using RabbitMQ.Client;

namespace Cardinal.Plumbing;

public class RabbitMqMessageBus(RabbitMqConnection connection) : IMessageBus {
	// With confirmations on, publishing doesn't finish until RabbitMQ says it has the message.
	private static readonly CreateChannelOptions options = new(
		publisherConfirmationsEnabled: true,
		publisherConfirmationTrackingEnabled: true
	);

	public Task SendAsync<T>(T command, CancellationToken cancel = default) where T : ICommand
		=> SendAsync(MessageEnvelope.For(command), cancel);

	public Task PublishAsync<T>(T @event, CancellationToken cancel = default) where T : IEvent
		=> SendAsync(MessageEnvelope.For(@event), cancel);

	public async Task SendAsync(MessageEnvelope message, CancellationToken cancel = default) {
		await using var channel = await connection.CreateChannelAsync(options, cancel);
		var properties = new BasicProperties {
			MessageId = message.MessageId.ToString(),
			Type = message.Type,
			ContentType = "application/json",
			Persistent = true
		};
		MessageTracing.WriteHeader(properties, message.TraceParent);
		var body = Encoding.UTF8.GetBytes(message.Body);
		if (message.IsEvent) {
			var exchange = await Topology.DeclareEventExchangeAsync(channel, message.Type, cancel);
			await channel.BasicPublishAsync(
				exchange,
				routingKey: "",
				mandatory: false,
				properties,
				body,
				cancel
			);
		} else {
			var queue = await Topology.DeclareCommandQueueAsync(channel, message.Type, cancel);
			// RabbitMQ's default exchange, "", delivers to the queue with the same name as the routing
			// key.
			await channel.BasicPublishAsync(
				exchange: "",
				routingKey: queue,
				mandatory: false,
				properties,
				body,
				cancel
			);
		}
	}
}