using System.Text.Json;
using Cardinal.Messages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Cardinal.Plumbing;

/// <summary>Receives one type of message, and gives each one to its handler.</summary>
public class MessageConsumer<T>(
	RabbitMqConnection connection,
	IServiceScopeFactory scopes,
	IHostEnvironment environment,
	ILogger<MessageConsumer<T>> logger
) : BackgroundService {

	private const ushort MESSAGES_AT_ONCE = 10;

	protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
		var options = new CreateChannelOptions(
			publisherConfirmationsEnabled: false,
			publisherConfirmationTrackingEnabled: false,
			consumerDispatchConcurrency: MESSAGES_AT_ONCE
		);
		await using var channel = await connection.CreateChannelAsync(options, stoppingToken);

		// Don't give us any more until we've finished some of the ones we've got.
		await channel.BasicQosAsync(
			prefetchSize: 0,
			prefetchCount: MESSAGES_AT_ONCE,
			global: false,
			stoppingToken
		);

		var queue = typeof(T).IsAssignableTo(typeof(IEvent))
			? await Topology.DeclareSubscriberQueueAsync(
				channel,
				typeof(T).Name,
				environment.ApplicationName,
				stoppingToken
			)
			: await Topology.DeclareCommandQueueAsync(channel, typeof(T).Name, stoppingToken);

		var consumer = new AsyncEventingBasicConsumer(channel);
		consumer.ReceivedAsync += (_, delivery) => ReceiveAsync(channel, delivery, stoppingToken);
		await channel.BasicConsumeAsync(queue, autoAck: false, consumer, stoppingToken);

		await Task.Delay(Timeout.Infinite, stoppingToken);
	}

	private async Task ReceiveAsync(
		IChannel channel,
		BasicDeliverEventArgs delivery,
		CancellationToken stoppingToken
	) {
		try {
			var message = JsonSerializer.Deserialize<T>(delivery.Body.Span, JsonSerializerOptions.Web)!;
			logger.LogInformation("Received {Message}", message);
			await HandleAsync(message, delivery.BasicProperties.MessageId, stoppingToken);
			await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, stoppingToken);
		} catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) {
			// We're shutting down. We haven't acknowledged the message, so RabbitMQ will give it to
			// somebody else.
		} catch (JsonException exception) {
			logger.LogError(
				exception,
				"This isn't a {Type} message, and it never will be. Moving it to the dead letters.",
				typeof(T).Name
			);
			await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false, stoppingToken);
		} catch (Exception exception) {
			logger.LogError(
				exception,
				"Couldn't handle a {Type} message. Putting it back in the queue.",
				typeof(T).Name
			);
			await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
			// "Reject" counts towards the queue's delivery limit. "Nack" doesn't, so the message would go
			// round for ever.
			await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: true, stoppingToken);
		}
	}

	private async Task HandleAsync(T message, string? messageId, CancellationToken stoppingToken) {
		await using var scope = scopes.CreateAsyncScope();
		var handler = scope.ServiceProvider.GetRequiredService<IMessageHandler<T>>();
		var inbox = scope.ServiceProvider.GetService<IInbox>();
		if (inbox is null || !Guid.TryParse(messageId, out var id)) {
			await handler.HandleAsync(message, stoppingToken);
		} else {
			await inbox.HandleOnceAsync(
				id,
				() => handler.HandleAsync(message, stoppingToken),
				stoppingToken
			);
		}
	}
}
