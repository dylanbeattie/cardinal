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
		=> UpdateAsync(message.QuoteRequestId, ValuationStatus.Unavailable, null, cancel);

	private async Task UpdateAsync(
		Guid id,
		ValuationStatus status,
		int? value,
		CancellationToken cancel
	) {
		var request = await db.QuoteRequests.FindAsync([id], cancel);
		if (request is null) return;
		request.ValuationStatus = status;
		request.EstimatedValue = value;
		await db.SaveChangesAsync(cancel);
	}
}