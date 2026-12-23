using Cardinal.Plumbing;
using Cardinal.WebApp.Data;
using Microsoft.EntityFrameworkCore;

namespace Cardinal.WebApp.Messaging;

/// <summary>Sends the messages in the outbox, and deletes each one once RabbitMQ has it.</summary>
public class OutboxDispatcher(IServiceScopeFactory scopes, RabbitMqMessageBus rabbitmq, ILogger<OutboxDispatcher> logger) : BackgroundService {
	protected override async Task ExecuteAsync(CancellationToken stopping) {
		using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(200));
		while (await timer.WaitForNextTickAsync(stopping)) {
			try {
				await SendAllAsync(stopping);
			} catch (Exception exception) when (!stopping.IsCancellationRequested) {
				logger.LogError(exception, "Couldn't send the messages in the outbox. They're still there, so we'll try again in a second.");
				await Task.Delay(TimeSpan.FromSeconds(1), stopping);
			}
		}
	}

	private async Task SendAllAsync(CancellationToken stopping) {
		await using var scope = scopes.CreateAsyncScope();
		var db = scope.ServiceProvider.GetRequiredService<CardinalDbContext>();
		foreach (var message in await db.OutboxMessages.OrderBy(message => message.Id).Take(100).ToListAsync(stopping)) {
			await rabbitmq.SendAsync(new(message.MessageId, message.Type, message.IsEvent, message.Body), stopping);
			// If we crash here, we'll send this message again. It'll have the same ID, so the receiver can tell.
			db.OutboxMessages.Remove(message);
			await db.SaveChangesAsync(stopping);
		}
	}
}