using System.Net;
using System.Net.Http.Json;
using Cardinal.Messages;
using Cardinal.Plumbing;

namespace Cardinal.VehicleService;

public class LookupVehicleHandler(
	IHttpClientFactory http,
	VehicleInformationSettings settings
) : IHandleMessages<LookupVehicle> {
	public async Task Handle(LookupVehicle message, IMessageHandlerContext context) {
		VehicleReply? vehicle;
		try {
			vehicle = await ActuallyLookupVehicleAsync(message.Registration, context.CancellationToken);
		} catch (Exception) when (context.IsLastTry) {
			await context.Publish(new VehicleLookupFailed(message.QuoteRequestId));
			return;
		}

		if (vehicle is null) {
			await context.Publish(new VehicleNotRecognised(message.QuoteRequestId));
			return;
		}
		var found = new VehicleFound(
			message.QuoteRequestId,
			vehicle.Registration,
			vehicle.Make,
			vehicle.Model,
			vehicle.PrimaryColour,
			vehicle.FuelType switch {
				"Petrol" => FuelType.Petrol,
				"Diesel" => FuelType.Diesel,
				"Electric" => FuelType.Electric,
				"Hybrid Electric (Clean)" or "Electric Diesel" => FuelType.Hybrid,
				_ => FuelType.Other
			},
			vehicle.BodyType,
			vehicle.Transmission,
			vehicle.ManufactureDate.Year,
			vehicle.EngineSize
		);
		await context.Publish(found);
	}

	/// <summary>Returns null if the service says there's no such registration number.</summary>
	private async Task<VehicleReply?> ActuallyLookupVehicleAsync(
		string registration,
		CancellationToken cancel
	) {
		using var client = http.CreateClient();
		var url = $"{settings.Url}"
			+ $"/v1/trade/vehicles/registration/{Uri.EscapeDataString(registration)}";
		using var response = await client.GetAsync(url, cancel);
		if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound) return null;
		response.EnsureSuccessStatusCode();
		return await response.Content.ReadFromJsonAsync<VehicleReply>(cancel);
	}
}
