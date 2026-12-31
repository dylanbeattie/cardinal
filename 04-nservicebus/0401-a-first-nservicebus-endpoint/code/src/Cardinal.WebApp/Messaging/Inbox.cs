using Cardinal.Plumbing;
using Cardinal.WebApp.Data;
using Microsoft.EntityFrameworkCore;

namespace Cardinal.WebApp.Messaging;

public class Inbox(CardinalDbContext db, ILogger<Inbox> logger) : IInbox {
	public async Task HandleOnceAsync(Guid messageId, Func<Task> handle, CancellationToken cancel) {
		// Everything the handler does to the database is in here, with the record of having done it.
		// Both are saved, or neither.
		await using var transaction = await db.Database.BeginTransactionAsync(cancel);
		if (await db.ProcessedMessages.AnyAsync(message => message.MessageId == messageId, cancel)) {
			logger.LogInformation("We've already handled message {MessageId}. Ignoring it.", messageId);
			return;
		}

		db.ProcessedMessages.Add(new() { MessageId = messageId, ProcessedAt = DateTime.UtcNow });
		await handle();
		await db.SaveChangesAsync(cancel);
		await transaction.CommitAsync(cancel);
	}
}