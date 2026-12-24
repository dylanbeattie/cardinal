using System.Net;
using Cardinal.WebApp.Controllers;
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
		var request = app.Query(db => db.QuoteRequests.Single());
		redirect.RouteValues!["id"].ShouldBe(request.Id);
		request.Make.ShouldBe("SEAT");
		request.YearOfManufacture.ShouldBe(2012);
		request.EngineSize.ShouldBe(1198);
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

		app.Query(db => db.QuoteRequests.Single()).EngineSize.ShouldBeNull();
	}

	[Fact]
	public void A_registration_the_service_rejects_goes_back_to_the_form() {
		app.External.Get(
			FakeExternalServices.VEHICLE,
			"""{ "title": "Invalid registration number" }""",
			HttpStatusCode.BadRequest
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

	public void Dispose() => app.Dispose();
}