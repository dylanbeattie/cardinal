using System.Net;
using System.Net.Http.Json;
using Cardinal.Messages;
using Cardinal.Plumbing;

namespace Cardinal.VehicleService;

public class LookupVehicleHandler(
	IMessageBus bus,
	Retry retry,
	IHttpClientFactory http,
	VehicleInformationSettings settings
) : IMessageHandler<LookupVehicle> {
	public async Task HandleAsync(LookupVehicle message, CancellationToken cancel) {
		VehicleReply? vehicle;
		try {
			vehicle = await retry.RunAsync(
				$"look up {message.Registration}",
				token => ActuallyLookupVehicleAsync(message.Registration, token),
				cancel
			);
		} catch (Exception) when (!cancel.IsCancellationRequested) {
			await bus.PublishAsync(new VehicleLookupFailed(message.QuoteRequestId), cancel);
			return;
		}

		if (vehicle is null) {
			await bus.PublishAsync(new VehicleNotRecognised(message.QuoteRequestId), cancel);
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
		await bus.PublishAsync(found, cancel);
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
