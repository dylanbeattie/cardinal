using System.Net;
using System.Text.Json;
using Cardinal.VehicleValuationService;
using static Cardinal.ExternalServices.Tests.HttpExtensions;

namespace Cardinal.ExternalServices.Tests.Valuation;

public class VehicleValuationTests {
	private static Task<ServiceHost> StartAsync() => ServiceHost.StartAsync(b => b.AddVehicleValuation(), a => a.MapVehicleValuation());

	private static string Request(string make = "FORD", string model = "FOCUS", int year = 2018, int? mileage = 60000, string fuel = "Petrol", int engine = 1598) => $$"""
		{
			"registration": "ab12 cde", "make": "{{make}}", "model": "{{model}}", "yearOfManufacture": {{year}},
			"fuelType": "{{fuel}}", "engineSize": {{engine}}{{(mileage is null ? "" : $", \"mileage\": {mileage}")}}
		}
		""";

	private static async Task<JsonElement> ValueAsync(ServiceHost host, string request) {
		var response = await host.Client.SendAsync(HttpMethod.Post, "/v1/valuations", Json(request));
		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		return await response.JsonAsync();
	}

	private static int Estimate(JsonElement valuation) => valuation.GetProperty("estimatedValue").GetInt32();

	[Fact]
	public async Task A_vehicle_gets_a_value_and_a_range() {
		await using var host = await StartAsync();
		var valuation = await ValueAsync(host, Request());
		valuation.GetProperty("registration").GetString().ShouldBe("AB12CDE");
		valuation.GetProperty("currency").GetString().ShouldBe("GBP");
		var estimate = Estimate(valuation);
		estimate.ShouldBeInRange(3000, 20000);
		valuation.GetProperty("lowValue").GetInt32().ShouldBeLessThan(estimate);
		valuation.GetProperty("highValue").GetInt32().ShouldBeGreaterThan(estimate);
		(estimate % 25).ShouldBe(0);
		valuation.GetProperty("valuationDate").GetString().ShouldBe("2026-12-15");
	}

	[Fact]
	public async Task The_same_vehicle_always_gets_the_same_value() {
		await using var host = await StartAsync();
		Estimate(await ValueAsync(host, Request())).ShouldBe(Estimate(await ValueAsync(host, Request())));
	}

	[Fact]
	public async Task Older_cars_are_worth_less() {
		await using var host = await StartAsync();
		Estimate(await ValueAsync(host, Request(year: 2012, mileage: null))).ShouldBeLessThan(Estimate(await ValueAsync(host, Request(year: 2022, mileage: null))));
	}

	[Fact]
	public async Task More_miles_are_worth_less() {
		await using var host = await StartAsync();
		Estimate(await ValueAsync(host, Request(mileage: 120000))).ShouldBeLessThan(Estimate(await ValueAsync(host, Request(mileage: 20000))));
	}

	[Fact]
	public async Task Premium_makes_are_worth_more() {
		await using var host = await StartAsync();
		Estimate(await ValueAsync(host, Request(make: "PORSCHE", model: "911"))).ShouldBeGreaterThan(Estimate(await ValueAsync(host, Request(make: "DACIA", model: "SANDERO"))));
	}

	[Fact]
	public async Task Without_a_mileage_an_average_one_is_assumed() {
		await using var host = await StartAsync();
		var valuation = await ValueAsync(host, Request(year: 2016, mileage: null));
		valuation.GetProperty("mileageEstimated").GetBoolean().ShouldBeTrue();
		valuation.GetProperty("mileage").GetInt32().ShouldBe(10 * Valuer.AVERAGE_ANNUAL_MILEAGE);
	}

	[Fact]
	public async Task Invalid_requests_get_a_validation_problem() {
		await using var host = await StartAsync();
		var response = await host.Client.SendAsync(HttpMethod.Post, "/v1/valuations", Json("""{ "make": "FORD", "yearOfManufacture": 1850, "mileage": -1 }"""));
		response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
		var errors = (await response.JsonAsync()).GetProperty("errors");
		errors.EnumerateObject().Select(e => e.Name).ShouldBe(["model", "yearOfManufacture", "mileage"], ignoreOrder: true);
	}

	[Fact]
	public async Task The_api_can_be_made_to_fail() {
		await using var host = await StartAsync();
		var response = await host.Client.SendAsync(HttpMethod.Post, "/v1/valuations", Json(Request()), simulateFailure: "server-error");
		response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
	}
}
