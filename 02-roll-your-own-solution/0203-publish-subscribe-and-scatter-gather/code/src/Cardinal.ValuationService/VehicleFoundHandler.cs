using System.Net.Http.Json;
using Cardinal.Messages;
using Cardinal.Plumbing;

namespace Cardinal.ValuationService;

public class VehicleFoundHandler(
	IMessageBus bus,
	Retry retry,
	IHttpClientFactory http,
	IConfiguration configuration
) : IMessageHandler<VehicleFound> {
	private record ValuationReply(int EstimatedValue);

	public async Task HandleAsync(VehicleFound vehicle, CancellationToken stopping) {
		int value;
		try {
			value = await retry.RunAsync(
				$"value {vehicle.Registration}",
				cancel => ActuallyGetValueAsync(vehicle, cancel),
				stopping
			);
		} catch (Exception) when (!stopping.IsCancellationRequested) {
			await bus.PublishAsync(new VehicleValuationFailed(vehicle.QuoteRequestId), stopping);
			return;
		}
		await bus.PublishAsync(new VehicleValued(vehicle.QuoteRequestId, value), stopping);
	}

	private async Task<int> ActuallyGetValueAsync(VehicleFound vehicle, CancellationToken cancel) {
		using var client = http.CreateClient();
		var url = $"{configuration["VehicleValuation:Url"]}/v1/valuations";
		using var response = await client.PostAsJsonAsync(url, new {
			vehicle.Registration,
			vehicle.Make,
			vehicle.Model,
			vehicle.YearOfManufacture,
			vehicle.FuelType,
			EngineSize = vehicle.EngineSizeInCc
		}, cancel);
		response.EnsureSuccessStatusCode();
		var reply = await response.Content.ReadFromJsonAsync<ValuationReply>(cancel);
		return reply!.EstimatedValue;
	}
}
