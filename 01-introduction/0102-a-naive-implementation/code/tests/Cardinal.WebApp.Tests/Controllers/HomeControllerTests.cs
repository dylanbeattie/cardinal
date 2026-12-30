using System.Net;
using Cardinal.WebApp.Controllers;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Models;
using Microsoft.AspNetCore.Mvc;

namespace Cardinal.WebApp.Tests.Controllers;

public sealed class HomeControllerTests : IDisposable {
	private readonly CardinalApp app = new();

	[Fact]
	public void Looking_up_a_car_saves_it() {
		var result = app.CreateController<HomeController>()
			.Index(new RegistrationForm { Registration = "AB12CDE" });

		var redirect = result.ShouldBeOfType<RedirectToActionResult>();
		redirect.ActionName.ShouldBe("Vehicle");
		var quoteRequest = app.Query(db => db.QuoteRequests.Single());
		redirect.RouteValues!["id"].ShouldBe(quoteRequest.Id);
		quoteRequest.Make.ShouldBe("SEAT");
		quoteRequest.YearOfManufacture.ShouldBe(2012);
		quoteRequest.EngineSizeInCc.ShouldBe(1198);
	}

	[Fact]
	public void An_electric_car_has_no_engine_size() {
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

		app.CreateController<HomeController>().Index(new RegistrationForm { Registration = "AB12CDE" });

		app.Query(db => db.QuoteRequests.Single()).EngineSizeInCc.ShouldBeNull();
	}

	[Theory]
	[InlineData("Petrol", FuelType.Petrol)]
	[InlineData("Diesel", FuelType.Diesel)]
	[InlineData("Electric", FuelType.Electric)]
	[InlineData("Hybrid Electric (Clean)", FuelType.Hybrid)]
	[InlineData("Electric Diesel", FuelType.Hybrid)]
	[InlineData("LPG", FuelType.Other)]
	public void The_fuel_type_is_one_of_ours(string theirs, FuelType ours) {
		app.External.Get(FakeExternalServices.VEHICLE, $$"""
			{
				"registration": "AB12CDE",
				"make": "SEAT",
				"model": "IBIZA",
				"primaryColour": "Black",
				"fuelType": "{{theirs}}",
				"engineSize": null,
				"manufactureDate": "2012-05-14",
				"bodyType": "Hatchback",
				"transmission": "Manual"
			}
			""");

		app.CreateController<HomeController>().Index(new RegistrationForm { Registration = "AB12CDE" });

		app.Query(db => db.QuoteRequests.Single()).FuelType.ShouldBe(ours);
	}

	[Theory]
	[InlineData(HttpStatusCode.BadRequest)]
	[InlineData(HttpStatusCode.NotFound)]
	public void A_registration_the_service_rejects_goes_back_to_the_form(HttpStatusCode answer) {
		app.External.Get(
			FakeExternalServices.VEHICLE,
			"""{ "title": "Invalid registration number" }""",
			answer
		);
		var controller = app.CreateController<HomeController>();

		var result = controller.Index(new RegistrationForm { Registration = "AB12CDE" });

		result.ShouldBeOfType<ViewResult>();
		controller.ModelState.ShouldContainKey("Registration");
		app.Query(db => db.QuoteRequests.Count()).ShouldBe(0);
	}

	[Fact]
	public void Any_other_failure_is_an_exception() {
		app.External.Get(FakeExternalServices.VEHICLE, "", HttpStatusCode.InternalServerError);

		Should.Throw<HttpRequestException>(
			() => app.CreateController<HomeController>()
				.Index(new RegistrationForm { Registration = "AB12CDE" })
		);
	}

	[Fact]
	public void The_registration_number_is_saved_in_capitals_without_spaces() {
		app.External.Get(FakeExternalServices.VEHICLE, """
			{
				"registration": "ab12 cde",
				"make": "SEAT",
				"model": "IBIZA",
				"primaryColour": "Black",
				"fuelType": "Petrol",
				"engineSize": 1198,
				"manufactureDate": "2012-05-14",
				"bodyType": "Hatchback",
				"transmission": "Manual"
			}
			""");

		app.CreateController<HomeController>().Index(new RegistrationForm { Registration = "AB12CDE" });

		app.Query(db => db.QuoteRequests.Single()).Registration.ShouldBe("AB12CDE");
	}

	public void Dispose() => app.Dispose();
}