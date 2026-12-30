using Cardinal.Messages;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Messaging;

namespace Cardinal.WebApp.Handlers;

/// <summary>Saves whatever the vehicle service found out about the customer's car.</summary>
public class VehicleHandler(CardinalDbContext db, IConfiguration configuration)
	: IHandleMessages<VehicleFound>,
		IHandleMessages<VehicleNotRecognised>,
		IHandleMessages<StopWaitingForVehicle> {

	public async Task Handle(VehicleFound message, IMessageHandlerContext context) {
		await UpdateAsync(message.QuoteRequestId, request => {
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
		}, context.CancellationToken);

		// The valuation service heard about this car too. This is how long it's got.
		var seconds = configuration.GetValue("Vehicles:DeadlineSeconds", 15);
		await context.Send(new StopWaitingForValuation(message.QuoteRequestId), Deadline.In(seconds));
	}

	public Task Handle(VehicleNotRecognised message, IMessageHandlerContext context)
		=> UpdateAsync(
			message.QuoteRequestId,
			request => request.VehicleLookupStatus = VehicleLookupStatus.InvalidRegistration,
			context.CancellationToken
		);

	public Task Handle(StopWaitingForVehicle message, IMessageHandlerContext context)
		=> UpdateAsync(message.QuoteRequestId, request => {
			if (request.VehicleLookupStatus != VehicleLookupStatus.Pending) return;
			request.VehicleLookupStatus = VehicleLookupStatus.Failed;
		}, context.CancellationToken);

	private async Task UpdateAsync(Guid id, Action<QuoteRequest> update, CancellationToken cancel) {
		var request = await db.QuoteRequests.FindAsync([id], cancel);
		if (request is null) return;
		update(request);
		await db.SaveChangesAsync(cancel);
	}
}