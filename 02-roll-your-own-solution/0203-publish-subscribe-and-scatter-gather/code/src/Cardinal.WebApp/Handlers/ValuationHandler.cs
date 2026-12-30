using Cardinal.Messages;
using Cardinal.Plumbing;
using Cardinal.WebApp.Data;

namespace Cardinal.WebApp.Handlers;

/// <summary>Saves what the customer's car is worth.</summary>
public class ValuationHandler(CardinalDbContext db)
	: IMessageHandler<VehicleValued>, IMessageHandler<VehicleValuationFailed> {
	public Task HandleAsync(VehicleValued message, CancellationToken cancel)
		=> UpdateAsync(message.QuoteRequestId, ValuationStatus.Found, message.EstimatedValue, cancel);

	public Task HandleAsync(VehicleValuationFailed message, CancellationToken cancel)
		=> UpdateAsync(message.QuoteRequestId, ValuationStatus.Failed, null, cancel);

	private async Task UpdateAsync(
		Guid id,
		ValuationStatus status,
		int? value,
		CancellationToken cancel
	) {
		var quoteRequest = await db.QuoteRequests.FindAsync([id], cancel);
		if (quoteRequest is null) return;
		quoteRequest.ValuationStatus = status;
		quoteRequest.EstimatedValue = value;
		await db.SaveChangesAsync(cancel);
	}
}