using System.Net;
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
	public async Task Tries_again_after_a_garbage_reply() {
		External.GetInTurn(
			FakeExternalServices.VEHICLE,
			"{ \"registr",
			"{ \"registr",
			FakeExternalServices.VEHICLE_REPLY
		);

		(await Lookup()).ShouldBeOfType<VehicleFound>();

		External.Requests.Count.ShouldBe(3);
	}

	[Fact]
	public async Task Waits_longer_each_time() {
		// Longer than the first timeout, but not the second. ServiceTest sets the first one to a
		// second.
		External.GetSlowly(
			FakeExternalServices.VEHICLE,
			FakeExternalServices.VEHICLE_REPLY,
			TimeSpan.FromSeconds(1.5)
		);

		(await Lookup()).ShouldBeOfType<VehicleFound>();

		External.Requests.Count.ShouldBe(2);
	}

	[Fact]
	public async Task Gives_up_after_three_attempts() {
		External.Get(FakeExternalServices.VEHICLE, "", HttpStatusCode.InternalServerError);

		(await Lookup()).ShouldBe(new VehicleLookupFailed(command.QuoteRequestId));

		External.Requests.Count.ShouldBe(3);
	}

	[Theory]
	[InlineData(HttpStatusCode.BadRequest)]
	[InlineData(HttpStatusCode.NotFound)]
	public async Task Does_not_try_again_if_the_registration_isnt_valid(HttpStatusCode answer) {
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