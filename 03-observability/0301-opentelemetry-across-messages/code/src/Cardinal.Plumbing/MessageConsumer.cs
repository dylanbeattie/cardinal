using System.Diagnostics;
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
	PlumbingMetrics metrics,
	ILogger<MessageConsumer<T>> logger
) : BackgroundService {

	private const ushort MESSAGES_AT_ONCE = 10;

	protected override async Task ExecuteAsync(CancellationToken stopping) {
		var options = new CreateChannelOptions(
			publisherConfirmationsEnabled: false,
			publisherConfirmationTrackingEnabled: false,
			consumerDispatchConcurrency: MESSAGES_AT_ONCE
		);
		await using var channel = await connection.CreateChannelAsync(options, stopping);

		// Don't give us any more until we've finished some of the ones we've got.
		await channel.BasicQosAsync(
			prefetchSize: 0,
			prefetchCount: MESSAGES_AT_ONCE,
			global: false,
			stopping
		);

		var queue = typeof(T).IsAssignableTo(typeof(IEvent))
			? await Topology.DeclareSubscriberQueueAsync(
				channel,
				typeof(T).Name,
				environment.ApplicationName,
				stopping
			)
			: await Topology.DeclareCommandQueueAsync(channel, typeof(T).Name, stopping);

		var consumer = new AsyncEventingBasicConsumer(channel);
		consumer.ReceivedAsync += (_, delivery) => ReceiveAsync(channel, queue, delivery, stopping);
		await channel.BasicConsumeAsync(queue, autoAck: false, consumer, stopping);

		using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
		do {
			await MeasureAsync(channel, queue, stopping);
			await MeasureAsync(channel, Topology.DEAD_LETTERS, stopping);
		} while (await timer.WaitForNextTickAsync(stopping));
	}

	private async Task MeasureAsync(IChannel channel, string queue, CancellationToken stopping)
		=> metrics.SetQueueDepth(queue, await channel.MessageCountAsync(queue, stopping));

	private async Task ReceiveAsync(
		IChannel channel,
		string queue,
		BasicDeliverEventArgs delivery,
		CancellationToken stopping
	) {
		using var activity = MessageTracing.StartHandling(
			typeof(T).Name,
			queue,
			delivery.BasicProperties
		);
		var started = Stopwatch.GetTimestamp();
		try {
			var message = JsonSerializer.Deserialize<T>(delivery.Body.Span, JsonSerializerOptions.Web)!;
			logger.LogInformation("Received a {Type} message", typeof(T).Name);
			await HandleAsync(message, delivery.BasicProperties.MessageId, stopping);
			await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, stopping);
			metrics.MessageHandled(typeof(T).Name, Stopwatch.GetElapsedTime(started), error: null);
		} catch (OperationCanceledException) when (stopping.IsCancellationRequested) {
			// We're shutting down. We haven't acknowledged the message, so RabbitMQ will give it to
			// somebody else.
		} catch (JsonException exception) {
			RecordFailure(exception);
			logger.LogError(
				exception,
				"This isn't a {Type} message, and it never will be. Moving it to the dead letters.",
				typeof(T).Name
			);
			await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false, stopping);
		} catch (Exception exception) {
			RecordFailure(exception);
			logger.LogError(
				exception,
				"Couldn't handle a {Type} message. Putting it back in the queue.",
				typeof(T).Name
			);
			await Task.Delay(TimeSpan.FromSeconds(1), stopping);
			// "Reject" counts towards the queue's delivery limit. "Nack" doesn't, so the message would go
			// round for ever.
			await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: true, stopping);
		}

		void RecordFailure(Exception exception) {
			activity?.AddException(exception);
			activity?.SetStatus(ActivityStatusCode.Error, exception.Message);
			metrics.MessageHandled(typeof(T).Name, Stopwatch.GetElapsedTime(started), exception);
		}
	}

	private async Task HandleAsync(T message, string? messageId, CancellationToken stopping) {
		await using var scope = scopes.CreateAsyncScope();
		var handler = scope.ServiceProvider.GetRequiredService<IMessageHandler<T>>();
		var inbox = scope.ServiceProvider.GetService<IInbox>();
		if (inbox is null || !Guid.TryParse(messageId, out var id)) {
			await handler.HandleAsync(message, stopping);
		} else {
			await inbox.HandleOnceAsync(id, () => handler.HandleAsync(message, stopping), stopping);
		}
	}
}
