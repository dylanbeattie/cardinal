using Cardinal.Messages;
using Cardinal.Plumbing;
using Cardinal.WebApp.Data;

namespace Cardinal.WebApp.Handlers;

/// <summary>Saves whatever the vehicle service found out about the customer's car.</summary>
public class VehicleHandler(CardinalDbContext db)
	: IMessageHandler<VehicleFound>,
		IMessageHandler<VehicleNotRecognised>,
		IMessageHandler<VehicleLookupFailed> {

	public Task HandleAsync(VehicleFound message, CancellationToken cancel)
		=> UpdateAsync(message.QuoteRequestId, quoteRequest => {
			quoteRequest.VehicleLookupStatus = VehicleLookupStatus.Found;
			quoteRequest.Registration = message.Registration;
			quoteRequest.Make = message.Make;
			quoteRequest.Model = message.Model;
			quoteRequest.Colour = message.Colour;
			quoteRequest.FuelType = message.FuelType;
			quoteRequest.BodyType = message.BodyType;
			quoteRequest.Transmission = message.Transmission;
			quoteRequest.YearOfManufacture = message.YearOfManufacture;
			quoteRequest.EngineSizeInCc = message.EngineSizeInCc;
		}, cancel);

	public Task HandleAsync(VehicleNotRecognised message, CancellationToken cancel)
		=> UpdateAsync(
			message.QuoteRequestId,
			quoteRequest => quoteRequest.VehicleLookupStatus = VehicleLookupStatus.InvalidRegistration,
			cancel
		);

	public Task HandleAsync(VehicleLookupFailed message, CancellationToken cancel)
		=> UpdateAsync(
			message.QuoteRequestId,
			quoteRequest => quoteRequest.VehicleLookupStatus = VehicleLookupStatus.Failed,
			cancel
		);

	private async Task UpdateAsync(Guid id, Action<QuoteRequest> update, CancellationToken cancel) {
		var quoteRequest = await db.QuoteRequests.FindAsync([id], cancel);
		if (quoteRequest is null) return;
		update(quoteRequest);
		await db.SaveChangesAsync(cancel);
	}
}