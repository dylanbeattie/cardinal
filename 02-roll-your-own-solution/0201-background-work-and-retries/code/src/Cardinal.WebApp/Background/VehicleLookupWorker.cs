using System.Net;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Models;

namespace Cardinal.WebApp.Background;

/// <summary>
/// Looks up cars in the background, so that no customer's request has to wait for it.
/// </summary>
public class VehicleLookupWorker(
	VehicleLookupQueue queue,
	IServiceScopeFactory scopes,
	IHttpClientFactory http,
	IConfiguration configuration,
	ILogger<VehicleLookupWorker> logger
) : BackgroundService {

	protected override async Task ExecuteAsync(CancellationToken stopping) {
		await foreach (var request in queue.Dequeue(stopping)) {
			await LookUpAsync(request, stopping);
		}
	}

	private async Task LookUpAsync(
		VehicleLookupRequest lookupRequest,
		CancellationToken stopping
	) {
		try {
			await using var scope = scopes.CreateAsyncScope();
			var db = scope.ServiceProvider.GetRequiredService<CardinalDbContext>();
			var request = await db.QuoteRequests.FindAsync([lookupRequest.QuoteRequestId], stopping);
			if (request is null) return;

			await FindVehicleAsync(request, stopping);
			await db.SaveChangesAsync(stopping);
		} catch (Exception exception) when (!stopping.IsCancellationRequested) {
			// An exception that escapes from a BackgroundService stops the whole application.
			logger.LogError(
				exception,
				"Couldn't look up the car for quote request {Id}",
				lookupRequest.QuoteRequestId
			);
		}
	}

	private async Task FindVehicleAsync(QuoteRequest request, CancellationToken stopping) {
		var attempts = configuration.GetValue<int>("VehicleInformation:Attempts");
		var timeout = TimeSpan.FromSeconds(
			configuration.GetValue<double>("VehicleInformation:TimeoutSeconds")
		);
		var wait = TimeSpan.FromSeconds(
			configuration.GetValue<double>("VehicleInformation:WaitSeconds")
		);

		for (var attempt = 1; attempt <= attempts; attempt++) {
			try {
				var vehicle = await GetVehicleAsync(request.Registration, timeout, stopping);
				SaveVehicle(request, vehicle);
				return;
			} catch (Exception exception) when (!stopping.IsCancellationRequested) {
				logger.LogWarning(
					"Attempt {Attempt} of {Attempts} to look up {Registration} failed: {Message}",
					attempt,
					attempts,
					request.Registration,
					exception.Message
				);
			}
			if (attempt == attempts) break;
			timeout *= 2;
			await Task.Delay(wait, stopping);
			wait *= 2;
		}
		request.VehicleLookupStatus = VehicleLookupStatus.Failed;
	}

	/// <summary>Returns null if the service says the registration number isn't valid.</summary>
	private async Task<VehicleReply?> GetVehicleAsync(
		string registration,
		TimeSpan timeout,
		CancellationToken stopping
	) {
		using var client = http.CreateClient();
		client.Timeout = timeout;
		var url = $"{configuration["VehicleInformation:Url"]}"
			+ $"/v1/trade/vehicles/registration/{Uri.EscapeDataString(registration)}";
		using var response = await client.GetAsync(url, stopping);
		if (response.StatusCode == HttpStatusCode.BadRequest) return null;
		response.EnsureSuccessStatusCode();
		return await response.Content.ReadFromJsonAsync<VehicleReply>(stopping);
	}

	private static void SaveVehicle(QuoteRequest request, VehicleReply? vehicle) {
		if (vehicle is null) {
			request.VehicleLookupStatus = VehicleLookupStatus.InvalidRegistration;
			return;
		}
		request.VehicleLookupStatus = VehicleLookupStatus.Found;
		request.Registration = vehicle.Registration;
		request.Make = vehicle.Make;
		request.Model = vehicle.Model;
		request.Colour = vehicle.PrimaryColour;
		request.FuelType = vehicle.FuelType switch {
			"Petrol" => FuelType.Petrol,
			"Diesel" => FuelType.Diesel,
			"Electric" => FuelType.Electric,
			"Hybrid Electric (Clean)" or "Electric Diesel" => FuelType.Hybrid,
			_ => FuelType.Other
		};
		request.BodyType = vehicle.BodyType;
		request.Transmission = vehicle.Transmission;
		request.YearOfManufacture = vehicle.ManufactureDate.Year;
		request.EngineSizeInCc = vehicle.EngineSize;
	}
}