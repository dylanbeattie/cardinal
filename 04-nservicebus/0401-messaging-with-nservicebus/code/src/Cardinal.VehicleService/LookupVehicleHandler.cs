using System.Net;
using System.Net.Http.Json;
using Cardinal.Messages;
using Cardinal.Plumbing;

namespace Cardinal.VehicleService;

public class LookupVehicleHandler(
	IHttpClientFactory http,
	VehicleInformationSettings settings
) : IHandleMessages<LookupVehicle> {
	public async Task Handle(LookupVehicle command, IMessageHandlerContext context) {
		VehicleReply? vehicle;
		try {
			vehicle = await ActuallyLookupVehicleAsync(command.Registration, context.CancellationToken);
		} catch (Exception) when (context.IsLastTry) {
			await context.Publish(new VehicleLookupFailed(command.QuoteRequestId));
			return;
		}

		if (vehicle is null) {
			await context.Publish(new VehicleNotRecognised(command.QuoteRequestId));
			return;
		}
		var found = new VehicleFound(
			command.QuoteRequestId,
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

	/// <summary>Returns null if the service says the registration number isn't valid.</summary>
	private async Task<VehicleReply?> ActuallyLookupVehicleAsync(
		string registration,
		CancellationToken cancel
	) {
		using var client = http.CreateClient();
		var url = $"{settings.Url}"
			+ $"/v1/trade/vehicles/registration/{Uri.EscapeDataString(registration)}";
		using var response = await client.GetAsync(url, cancel);
		if (response.StatusCode == HttpStatusCode.BadRequest) return null;
		response.EnsureSuccessStatusCode();
		return await response.Content.ReadFromJsonAsync<VehicleReply>(cancel);
	}
}
