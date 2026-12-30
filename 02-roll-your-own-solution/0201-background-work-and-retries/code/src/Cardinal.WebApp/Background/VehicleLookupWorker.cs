using System.Net;
using Cardinal.WebApp.Configuration;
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
	VehicleInformationSettings settings,
	ILogger<VehicleLookupWorker> logger
) : BackgroundService {
	protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
		await foreach (var request in queue.Dequeue(stoppingToken)) {
			await LookupAsync(request, stoppingToken);
		}
	}

	private async Task LookupAsync(
		VehicleLookupRequest lookupRequest,
		CancellationToken stoppingToken
	) {
		try {
			await using var scope = scopes.CreateAsyncScope();
			var db = scope.ServiceProvider.GetRequiredService<CardinalDbContext>();
			var quoteRequest =
				await db.QuoteRequests.FindAsync([lookupRequest.QuoteRequestId], stoppingToken);
			if (quoteRequest is null) return;

			var (status, reply) = await LookupVehicleAsync(quoteRequest, stoppingToken);
			quoteRequest.VehicleLookupStatus = status;
			if (reply != null) quoteRequest.UpdateFromVehicleReply(reply);
			await db.SaveChangesAsync(stoppingToken);
		} catch (Exception exception) when (!stoppingToken.IsCancellationRequested) {
			// An exception that escapes from a BackgroundService stops the whole application.
			logger.LogError(
				exception,
				"Couldn't look up the car for quote request {Id}",
				lookupRequest.QuoteRequestId
			);
		}
	}

	private async Task<(VehicleLookupStatus, VehicleReply?)> LookupVehicleAsync(
		QuoteRequest quoteRequest, CancellationToken stoppingToken) {
		var attempt = 1;
		var attempts = settings.Attempts;
		var timeout = settings.Timeout;
		var wait = settings.Wait;
		while (true) {
			try {
				return await ActuallyLookupVehicleAsync(quoteRequest.Registration, timeout, stoppingToken);
			} catch (Exception exception) when (!stoppingToken.IsCancellationRequested) {
				logger.LogWarning(
					"Attempt {Attempt} of {Attempts} to look up {Registration} failed: {Message}",
					attempt, attempts, quoteRequest.Registration, exception.Message
				);
			}

			if (attempt >= attempts) break;
			attempt++;
			timeout *= 2;
			await Task.Delay(wait, stoppingToken);
			wait *= 2;
		}

		return (VehicleLookupStatus.Failed, null);
	}

	/// <summary>Asks the service once. Throws an exception if it doesn't answer.</summary>
	private async Task<(VehicleLookupStatus, VehicleReply?)> ActuallyLookupVehicleAsync(
		string registration,
		TimeSpan timeout,
		CancellationToken stoppingToken
	) {
		using var client = http.CreateClient();
		client.Timeout = timeout;
		var url = $"{settings.Url}"
			+ $"/v1/trade/vehicles/registration/{Uri.EscapeDataString(registration)}";
		using var response = await client.GetAsync(url, stoppingToken);
		if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound)
			return (VehicleLookupStatus.InvalidRegistration, null);
		response.EnsureSuccessStatusCode();
		var reply = await response.Content.ReadFromJsonAsync<VehicleReply>(stoppingToken);
		return (VehicleLookupStatus.Found, reply);
	}
}
