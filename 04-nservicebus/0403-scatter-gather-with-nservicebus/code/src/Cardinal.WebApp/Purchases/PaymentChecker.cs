using Cardinal.Messages;
using Cardinal.Plumbing;
using Cardinal.WebApp.Data;
using Microsoft.EntityFrameworkCore;

namespace Cardinal.WebApp.Purchases;

/// <summary>
/// Asks about payments that we haven't heard about, because the customer never came back to tell
/// us.
/// </summary>
public class PaymentChecker(CardinalDbContext db, IMessageBus bus, IConfiguration configuration) {
	public async Task CheckOverduePaymentsAsync(CancellationToken cancel) {
		var overdue = await db.Purchases
			.Where(
				purchase => purchase.State == PurchaseState.AwaitingPayment
					&& purchase.NextCheckAt < DateTime.UtcNow
			)
			.ToListAsync(cancel);
		foreach (var purchase in overdue) {
			await bus.SendAsync(new CheckPayment(purchase.Id, purchase.PaymentSessionId!), cancel);
			var seconds = configuration.GetValue("Payments:CheckEverySeconds", 60);
			purchase.NextCheckAt = DateTime.UtcNow.AddSeconds(seconds);
			purchase.Version++;
		}
		await db.SaveChangesAsync(cancel);
	}
}