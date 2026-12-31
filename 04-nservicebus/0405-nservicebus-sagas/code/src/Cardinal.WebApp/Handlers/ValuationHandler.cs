using Cardinal.Messages;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Messaging;

namespace Cardinal.WebApp.Handlers;

/// <summary>Saves what the customer's car is worth.</summary>
public class ValuationHandler(CardinalDbContext db)
	: IHandleMessages<VehicleValued>, IHandleMessages<StopWaitingForValuation> {

	public Task Handle(VehicleValued message, IMessageHandlerContext context)
		=> UpdateAsync(message.QuoteRequestId, quoteRequest => {
			quoteRequest.ValuationStatus = ValuationStatus.Found;
			quoteRequest.EstimatedValue = message.EstimatedValue;
		}, context.CancellationToken);

	public Task Handle(StopWaitingForValuation message, IMessageHandlerContext context)
		=> UpdateAsync(message.QuoteRequestId, quoteRequest => {
			if (quoteRequest.ValuationStatus != ValuationStatus.Pending) return;
			quoteRequest.ValuationStatus = ValuationStatus.Failed;
		}, context.CancellationToken);

	private async Task UpdateAsync(Guid id, Action<QuoteRequest> update, CancellationToken cancel) {
		var quoteRequest = await db.QuoteRequests.FindAsync([id], cancel);
		if (quoteRequest is null) return;
		update(quoteRequest);
		await db.SaveChangesAsync(cancel);
	}
}