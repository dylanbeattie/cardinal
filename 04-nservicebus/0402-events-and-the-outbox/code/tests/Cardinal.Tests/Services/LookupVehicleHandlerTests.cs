using System.Net;
using System.Text.Json;
using Cardinal.Messages;
using Cardinal.VehicleService;

namespace Cardinal.Tests.Services;

public sealed class LookupVehicleHandlerTests()
	: ServiceTest(("VehicleInformation:Url", "http://localhost:5236")) {
	private readonly LookupVehicle command = new(Guid.NewGuid(), "AB12CDE");

	[Fact]
	public async Task A_car_is_found()
		=> (await Lookup())
			.ShouldBe(new VehicleFound(
				command.QuoteRequestId,
				"AB12CDE",
				"SEAT",
				"IBIZA",
				"Black",
				FuelType.Petrol,
				"Hatchback",
				"Manual",
				2012,
				1198
			));

	[Fact]
	public async Task If_the_service_is_down_the_message_fails() {
		External.Get(FakeExternalServices.VEHICLE, "", HttpStatusCode.InternalServerError);

		await Should.ThrowAsync<HttpRequestException>(Lookup);

		Bus.Messages.ShouldBeEmpty();
	}

	[Fact]
	public async Task If_the_last_try_fails_we_say_so() {
		External.Get(FakeExternalServices.VEHICLE, "", HttpStatusCode.InternalServerError);
		IsLastTry = true;

		(await Lookup()).ShouldBe(new VehicleLookupFailed(command.QuoteRequestId));
	}

	[Fact]
	public async Task A_garbage_reply_fails_too() {
		External.Get(FakeExternalServices.VEHICLE, "{ \"registr");

		await Should.ThrowAsync<JsonException>(Lookup);
	}

	[Theory]
	[InlineData(HttpStatusCode.BadRequest)]
	[InlineData(HttpStatusCode.NotFound)]
	public async Task A_registration_that_isnt_valid_is_an_answer_and_not_a_failure(HttpStatusCode answer) {
		External.Get(FakeExternalServices.VEHICLE, "", answer);

		(await Lookup()).ShouldBe(new VehicleNotRecognised(command.QuoteRequestId));

		External.Requests.Count.ShouldBe(1);
	}

	[Theory]
	[InlineData("Petrol", FuelType.Petrol)]
	[InlineData("Diesel", FuelType.Diesel)]
	[InlineData("Electric", FuelType.Electric)]
	[InlineData("Hybrid Electric (Clean)", FuelType.Hybrid)]
	[InlineData("Electric Diesel", FuelType.Hybrid)]
	[InlineData("LPG", FuelType.Other)]
	public async Task The_fuel_type_is_one_of_ours(string theirs, FuelType ours) {
		External.Get(
			FakeExternalServices.VEHICLE,
			FakeExternalServices.VEHICLE_REPLY.Replace("Petrol", theirs)
		);

		(await Lookup()).ShouldBeOfType<VehicleFound>().FuelType.ShouldBe(ours);
	}

	private Task<object> Lookup() => Handle<LookupVehicleHandler, LookupVehicle>(command);
}