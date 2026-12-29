using System.Net;
using System.Threading.Channels;
using Cardinal.WebApp.Background;
using Cardinal.WebApp.Data;
using Microsoft.Extensions.DependencyInjection;

namespace Cardinal.WebApp.Tests.Background;

public sealed class VehicleLookupWorkerTests : IDisposable {
	private readonly CardinalApp app = new();

	[Fact]
	public async Task Saves_the_car() {
		var request = await app.WaitForVehicle(LookUp("AB12CDE"));

		request.VehicleLookupStatus.ShouldBe(VehicleLookupStatus.Found);
		request.Make.ShouldBe("SEAT");
		request.YearOfManufacture.ShouldBe(2012);
		request.EngineSizeInCc.ShouldBe(1198);
	}

	[Fact]
	public async Task An_electric_car_has_no_engine_size() {
		app.External.Get(FakeExternalServices.VEHICLE, """
			{
				"registration": "AB12CDE",
				"make": "TESLA",
				"model": "MODEL 3",
				"primaryColour": "White",
				"fuelType": "Electric",
				"engineSize": null,
				"manufactureDate": "2021-03-01",
				"bodyType": "Saloon",
				"transmission": "Automatic"
			}
			""");

		var request = await app.WaitForVehicle(LookUp("AB12CDE"));

		request.VehicleLookupStatus.ShouldBe(VehicleLookupStatus.Found);
		request.EngineSizeInCc.ShouldBeNull();
	}

	[Fact]
	public async Task Tries_again_after_a_garbage_reply() {
		app.External.GetInTurn(
			FakeExternalServices.VEHICLE,
			"{ \"registr",
			"{ \"registr",
			FakeExternalServices.VEHICLE_REPLY
		);

		var request = await app.WaitForVehicle(LookUp("AB12CDE"));

		request.VehicleLookupStatus.ShouldBe(VehicleLookupStatus.Found);
		app.External.Requests.Count.ShouldBe(3);
	}

	[Fact]
	public async Task Waits_longer_each_time() {
		// Longer than the first timeout, but not the second. CardinalApp sets the first one to a
		// second.
		app.External.GetSlowly(
			FakeExternalServices.VEHICLE,
			FakeExternalServices.VEHICLE_REPLY,
			TimeSpan.FromSeconds(1.5)
		);

		var request = await app.WaitForVehicle(LookUp("AB12CDE"));

		request.VehicleLookupStatus.ShouldBe(VehicleLookupStatus.Found);
		app.External.Requests.Count.ShouldBe(2);
	}

	[Fact]
	public async Task Gives_up_after_three_attempts() {
		app.External.Get(FakeExternalServices.VEHICLE, "", HttpStatusCode.InternalServerError);

		var request = await app.WaitForVehicle(LookUp("AB12CDE"));

		request.VehicleLookupStatus.ShouldBe(VehicleLookupStatus.Failed);
		app.External.Requests.Count.ShouldBe(3);
	}

	[Fact]
	public async Task Doesnt_try_again_if_the_registration_isnt_valid() {
		app.External.Get(
			FakeExternalServices.VEHICLE,
			"""{ "title": "Invalid registration number" }""",
			HttpStatusCode.BadRequest
		);

		var request = await app.WaitForVehicle(LookUp("AB12CDE"));

		request.VehicleLookupStatus.ShouldBe(VehicleLookupStatus.InvalidRegistration);
		app.External.Requests.Count.ShouldBe(1);
	}

	[Fact]
	public async Task A_slow_lookup_doesnt_hold_up_the_next_one() {
		app.External.GetSlowly(
			FakeExternalServices.VEHICLE.Replace("AB12CDE", "LK68XYZ"),
			FakeExternalServices.VEHICLE_REPLY,
			TimeSpan.FromSeconds(4)
		);
		var slow = LookUp("LK68XYZ");

		var request = await app.WaitForVehicle(LookUp("AB12CDE"));

		request.VehicleLookupStatus.ShouldBe(VehicleLookupStatus.Found);
		app.Query(db => db.QuoteRequests.Single(other => other.Id == slow)).VehicleLookupStatus
			.ShouldBe(VehicleLookupStatus.Pending);
	}

	[Theory]
	[InlineData("Petrol", FuelType.Petrol)]
	[InlineData("Diesel", FuelType.Diesel)]
	[InlineData("Electric", FuelType.Electric)]
	[InlineData("Hybrid Electric (Clean)", FuelType.Hybrid)]
	[InlineData("Electric Diesel", FuelType.Hybrid)]
	[InlineData("LPG", FuelType.Other)]
	public async Task The_fuel_type_is_one_of_ours(string theirs, FuelType ours) {
		app.External.Get(
			FakeExternalServices.VEHICLE,
			FakeExternalServices.VEHICLE_REPLY.Replace("Petrol", theirs)
		);

		var request = await app.WaitForVehicle(LookUp("AB12CDE"));

		request.FuelType.ShouldBe(ours);
	}

	/// <summary>Saves a registration number and queues the lookup, as the home page does.</summary>
	private Guid LookUp(string registration) {
		var request = new QuoteRequest { Registration = registration };
		app.Query(db => {
			db.QuoteRequests.Add(request);
			return db.SaveChanges();
		});
		app.Services
			.GetRequiredService<Channel<VehicleLookupRequest>>().Writer
			.TryWrite(new(request.Id))
			.ShouldBeTrue();
		return request.Id;
	}

	public void Dispose() => app.Dispose();
}