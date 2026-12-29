using System.Net;
using System.Net.Http.Json;
using Cardinal.Messages;
using Cardinal.Plumbing;

namespace Cardinal.VehicleService;

public class LookUpVehicleHandler(
	IMessageBus bus,
	Retry retry,
	IHttpClientFactory http,
	VehicleInformationSettings settings
) : IMessageHandler<LookUpVehicle> {
	public async Task HandleAsync(LookUpVehicle command, CancellationToken stopping) {
		VehicleReply? vehicle;
		try {
			vehicle = await retry.RunAsync(
				$"look up {command.Registration}",
				cancel => ActuallyLookupVehicleAsync(command.Registration, cancel),
				stopping
			);
		} catch (Exception) when (!stopping.IsCancellationRequested) {
			await bus.PublishAsync(new VehicleLookupFailed(command.QuoteRequestId), stopping);
			return;
		}

		if (vehicle is null) {
			await bus.PublishAsync(new VehicleNotRecognised(command.QuoteRequestId), stopping);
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
		await bus.PublishAsync(found, stopping);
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
