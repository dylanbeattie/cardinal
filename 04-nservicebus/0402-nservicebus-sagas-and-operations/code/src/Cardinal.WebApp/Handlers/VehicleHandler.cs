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
		await UpdateAsync(message.QuoteRequestId, quoteRequest => {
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
		}, context.CancellationToken);

		// The valuation service heard about this car too. This is how long it's got.
		var seconds = configuration.GetValue("Vehicles:DeadlineSeconds", 15);
		await context.Send(new StopWaitingForValuation(message.QuoteRequestId), Deadline.In(seconds));
	}

	public Task Handle(VehicleNotRecognised message, IMessageHandlerContext context)
		=> UpdateAsync(
			message.QuoteRequestId,
			quoteRequest => quoteRequest.VehicleLookupStatus = VehicleLookupStatus.InvalidRegistration,
			context.CancellationToken
		);

	public Task Handle(StopWaitingForVehicle message, IMessageHandlerContext context)
		=> UpdateAsync(message.QuoteRequestId, quoteRequest => {
			if (quoteRequest.VehicleLookupStatus != VehicleLookupStatus.Pending) return;
			quoteRequest.VehicleLookupStatus = VehicleLookupStatus.Failed;
		}, context.CancellationToken);

	private async Task UpdateAsync(Guid id, Action<QuoteRequest> update, CancellationToken cancel) {
		var quoteRequest = await db.QuoteRequests.FindAsync([id], cancel);
		if (quoteRequest is null) return;
		update(quoteRequest);
		await db.SaveChangesAsync(cancel);
	}
}