using Cardinal.Messages;
using Cardinal.Plumbing;
using Cardinal.WebApp.Data;
using Microsoft.EntityFrameworkCore;

namespace Cardinal.WebApp.Messaging;

/// <summary>Sends the messages in the outbox, and deletes each one once RabbitMQ has it.</summary>
public class OutboxDispatcher(
	IServiceScopeFactory scopes,
	RabbitMqMessageBus rabbitmq,
	NServiceBusBridge bridge,
	ILogger<OutboxDispatcher> logger
) : BackgroundService {
	protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
		using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(200));
		while (await timer.WaitForNextTickAsync(stoppingToken)) {
			try {
				await SendAllAsync(stoppingToken);
			} catch (Exception exception) when (!stoppingToken.IsCancellationRequested) {
				// They're still in the outbox, so nothing's lost.
				logger.LogError(
					exception,
					"Couldn't send the messages in the outbox. Trying again in a second."
				);
				await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
			}
		}
	}

	private async Task SendAllAsync(CancellationToken stoppingToken) {
		await using var scope = scopes.CreateAsyncScope();
		var db = scope.ServiceProvider.GetRequiredService<CardinalDbContext>();
		var messages = await db.OutboxMessages
			.AsNoTracking()
			.OrderBy(message => message.Id)
			.Take(100)
			.ToListAsync(stoppingToken);
		foreach (var message in messages) {
			var envelope = new MessageEnvelope(
				message.MessageId,
				message.Type,
				message.IsEvent,
				message.Body,
				message.TraceParent
			);
			if (message.Type == nameof(SendEmail)) {
				await bridge.SendEmailAsync(envelope, stoppingToken);
			} else {
				await rabbitmq.SendAsync(envelope, stoppingToken);
			}
			// If we crash here, we'll send this message again. It'll have the same ID, so the receiver
			// can tell.
			await db.OutboxMessages
				.Where(sent => sent.Id == message.Id)
				.ExecuteDeleteAsync(stoppingToken);
		}
	}
}