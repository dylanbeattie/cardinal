using System.Net;
using System.Text.Json;
using Cardinal.Messages;
using Cardinal.ValuationService;

namespace Cardinal.Tests.Services;

public sealed class VehicleFoundHandlerTests()
	: ServiceTest(("VehicleValuation:Url", "http://localhost:5237")) {
	private readonly VehicleFound vehicle = new(
		Guid.NewGuid(),
		"AB12CDE",
		"SEAT",
		"IBIZA",
		"Black",
		FuelType.Petrol,
		"Hatchback",
		"Manual",
		2012,
		1198
	);

	[Fact]
	public async Task A_car_is_valued() {
		(await Value()).ShouldBe(new VehicleValued(vehicle.QuoteRequestId, 2125));

		var sent = JsonDocument.Parse(
			External.RequestTo(FakeExternalServices.VALUATION).Body
		).RootElement;
		sent.GetProperty("make").GetString().ShouldBe("SEAT");
		sent.GetProperty("fuelType").GetString().ShouldBe("Petrol");
		sent.GetProperty("engineSize").GetInt32().ShouldBe(1198);
		sent.GetProperty("yearOfManufacture").GetInt32().ShouldBe(2012);
	}

	[Fact]
	public async Task If_the_service_is_down_the_message_fails() {
		External.Post(FakeExternalServices.VALUATION, "", HttpStatusCode.InternalServerError);

		await Should.ThrowAsync<HttpRequestException>(Value);

		Bus.Messages.ShouldBeEmpty();
	}

	[Fact]
	public async Task If_the_last_try_fails_we_say_so() {
		External.Post(FakeExternalServices.VALUATION, "", HttpStatusCode.InternalServerError);
		IsLastTry = true;

		(await Value()).ShouldBe(new VehicleValuationFailed(vehicle.QuoteRequestId));
	}

	private Task<object> Value() => Handle<VehicleFoundHandler, VehicleFound>(vehicle);
}