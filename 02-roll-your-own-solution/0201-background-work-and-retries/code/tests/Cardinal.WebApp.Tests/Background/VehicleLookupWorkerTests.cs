using System.Net;
using Cardinal.WebApp.Background;
using Cardinal.WebApp.Data;
using Microsoft.Extensions.DependencyInjection;

namespace Cardinal.WebApp.Tests.Background;

public sealed class VehicleLookupWorkerTests : IDisposable {
	private readonly CardinalApp app = new();

	[Fact]
	public async Task Saves_the_car() {
		var quoteRequest = await app.WaitForVehicle(Lookup("AB12CDE"));

		quoteRequest.VehicleLookupStatus.ShouldBe(VehicleLookupStatus.Found);
		quoteRequest.Make.ShouldBe("SEAT");
		quoteRequest.YearOfManufacture.ShouldBe(2012);
		quoteRequest.EngineSizeInCc.ShouldBe(1198);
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

		var quoteRequest = await app.WaitForVehicle(Lookup("AB12CDE"));

		quoteRequest.VehicleLookupStatus.ShouldBe(VehicleLookupStatus.Found);
		quoteRequest.EngineSizeInCc.ShouldBeNull();
	}

	[Fact]
	public async Task Tries_again_after_a_garbage_reply() {
		app.External.GetInTurn(
			FakeExternalServices.VEHICLE,
			"{ \"registr",
			"{ \"registr",
			FakeExternalServices.VEHICLE_REPLY
		);

		var quoteRequest = await app.WaitForVehicle(Lookup("AB12CDE"));

		quoteRequest.VehicleLookupStatus.ShouldBe(VehicleLookupStatus.Found);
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

		var quoteRequest = await app.WaitForVehicle(Lookup("AB12CDE"));

		quoteRequest.VehicleLookupStatus.ShouldBe(VehicleLookupStatus.Found);
		app.External.Requests.Count.ShouldBe(2);
	}

	[Fact]
	public async Task Gives_up_after_three_attempts() {
		app.External.Get(FakeExternalServices.VEHICLE, "", HttpStatusCode.InternalServerError);

		var quoteRequest = await app.WaitForVehicle(Lookup("AB12CDE"));

		quoteRequest.VehicleLookupStatus.ShouldBe(VehicleLookupStatus.Failed);
		app.External.Requests.Count.ShouldBe(3);
	}

	[Theory]
	[InlineData(HttpStatusCode.BadRequest)]
	[InlineData(HttpStatusCode.NotFound)]
	public async Task Does_not_try_again_if_the_registration_isnt_valid(HttpStatusCode answer) {
		app.External.Get(
			FakeExternalServices.VEHICLE,
			"""{ "title": "Invalid registration number" }""",
			answer
		);

		var quoteRequest = await app.WaitForVehicle(Lookup("AB12CDE"));

		quoteRequest.VehicleLookupStatus.ShouldBe(VehicleLookupStatus.InvalidRegistration);
		app.External.Requests.Count.ShouldBe(1);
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

		var quoteRequest = await app.WaitForVehicle(Lookup("AB12CDE"));

		quoteRequest.FuelType.ShouldBe(ours);
	}

	/// <summary>Saves a registration number and queues the lookup, as the home page does.</summary>
	private Guid Lookup(string registration) {
		var quoteRequest = new QuoteRequest { Registration = registration };
		app.Query(db => {
			db.QuoteRequests.Add(quoteRequest);
			return db.SaveChanges();
		});
		app.Services
			.GetRequiredService<VehicleLookupQueue>().Enqueue(new(quoteRequest.Id))
			.ShouldBeTrue();
		return quoteRequest.Id;
	}

	public void Dispose() => app.Dispose();
}