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
		=> UpdateAsync(message.QuoteRequestId, request => {
			request.VehicleLookupStatus = VehicleLookupStatus.Found;
			request.Registration = message.Registration;
			request.Make = message.Make;
			request.Model = message.Model;
			request.Colour = message.Colour;
			request.FuelType = message.FuelType;
			request.BodyType = message.BodyType;
			request.Transmission = message.Transmission;
			request.YearOfManufacture = message.YearOfManufacture;
			request.EngineSizeInCc = message.EngineSizeInCc;
		}, cancel);

	public Task HandleAsync(VehicleNotRecognised message, CancellationToken cancel)
		=> UpdateAsync(
			message.QuoteRequestId,
			request => request.VehicleLookupStatus = VehicleLookupStatus.InvalidRegistration,
			cancel
		);

	public Task HandleAsync(VehicleLookupFailed message, CancellationToken cancel)
		=> UpdateAsync(
			message.QuoteRequestId,
			request => request.VehicleLookupStatus = VehicleLookupStatus.Failed,
			cancel
		);

	private async Task UpdateAsync(Guid id, Action<QuoteRequest> update, CancellationToken cancel) {
		var request = await db.QuoteRequests.FindAsync([id], cancel);
		if (request is null) return;
		update(request);
		await db.SaveChangesAsync(cancel);
	}
}