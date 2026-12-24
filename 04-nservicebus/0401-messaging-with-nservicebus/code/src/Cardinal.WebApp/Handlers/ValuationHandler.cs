using Cardinal.Messages;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Messaging;

namespace Cardinal.WebApp.Handlers;

/// <summary>Saves what the customer's car is worth.</summary>
public class ValuationHandler(CardinalDbContext db)
	: IHandleMessages<VehicleValued>, IHandleMessages<StopWaitingForValuation> {

	public Task Handle(VehicleValued message, IMessageHandlerContext context)
		=> UpdateAsync(message.QuoteRequestId, request => {
			request.ValuationStatus = ValuationStatus.Found;
			request.EstimatedValue = message.EstimatedValue;
		}, context.CancellationToken);

	public Task Handle(StopWaitingForValuation message, IMessageHandlerContext context)
		=> UpdateAsync(message.QuoteRequestId, request => {
			if (request.ValuationStatus != ValuationStatus.LookingUp) return;
			request.ValuationStatus = ValuationStatus.Unavailable;
		}, context.CancellationToken);

	private async Task UpdateAsync(Guid id, Action<QuoteRequest> update, CancellationToken cancel) {
		var request = await db.QuoteRequests.FindAsync([id], cancel);
		if (request is null) return;
		update(request);
		await db.SaveChangesAsync(cancel);
	}
}