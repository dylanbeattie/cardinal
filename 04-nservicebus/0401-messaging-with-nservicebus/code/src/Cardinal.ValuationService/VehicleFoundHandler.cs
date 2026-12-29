using System.Net.Http.Json;
using Cardinal.Messages;

namespace Cardinal.ValuationService;

public class VehicleFoundHandler(
	IHttpClientFactory http,
	IConfiguration configuration
) : IHandleMessages<VehicleFound> {
	private record ValuationReply(int EstimatedValue);

	public async Task Handle(VehicleFound vehicle, IMessageHandlerContext context) {
		var value = await ActuallyGetValueAsync(vehicle, context.CancellationToken);
		await context.Publish(new VehicleValued(vehicle.QuoteRequestId, value));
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
