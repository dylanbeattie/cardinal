using Cardinal.Messages;
using Cardinal.WebApp.Data;

namespace Cardinal.WebApp.Purchases;

/// <summary>Gets any message for a purchase that's finished, and so doesn't have a saga.</summary>
public class LatePolicyHandler(
	CardinalDbContext db,
	ILogger<LatePolicyHandler> logger
) : ISagaNotFoundHandler {
	public async Task Handle(object message, IMessageProcessingContext context) {
		if (message is not PolicyActivated policy) return;
		var purchase = await db.Purchases.FindAsync([policy.PurchaseId], context.CancellationToken);
		if (purchase?.State != PurchaseState.Refunded) return;
		logger.LogError(
			"Purchase {Purchase} has a policy, {Policy}, and we've given their money back.",
			policy.PurchaseId,
			policy.PolicyNumber
		);
	}
}