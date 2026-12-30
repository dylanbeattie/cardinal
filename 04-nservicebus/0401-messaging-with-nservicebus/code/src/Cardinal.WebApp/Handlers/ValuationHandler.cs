using Cardinal.Messages;
using Cardinal.WebApp.Data;

namespace Cardinal.WebApp.Handlers;

/// <summary>Saves what the customer's car is worth.</summary>
public class ValuationHandler(CardinalDbContext db)
	: IHandleMessages<VehicleValued>, IHandleMessages<VehicleValuationFailed> {
	public Task Handle(VehicleValued message, IMessageHandlerContext context)
		=> UpdateAsync(
			message.QuoteRequestId,
			ValuationStatus.Found,
			message.EstimatedValue,
			context.CancellationToken
		);

	public Task Handle(VehicleValuationFailed message, IMessageHandlerContext context)
		=> UpdateAsync(
			message.QuoteRequestId,
			ValuationStatus.Failed,
			null,
			context.CancellationToken
		);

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