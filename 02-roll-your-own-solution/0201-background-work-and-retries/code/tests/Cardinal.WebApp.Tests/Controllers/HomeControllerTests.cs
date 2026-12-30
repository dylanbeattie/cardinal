using Cardinal.WebApp.Controllers;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Models;
using Microsoft.AspNetCore.Mvc;

namespace Cardinal.WebApp.Tests.Controllers;

public sealed class HomeControllerTests : IDisposable {
	private readonly CardinalApp app = new();

	[Fact]
	public void The_customer_does_not_wait_for_the_lookup() {
		app.External.GetSlowly(
			FakeExternalServices.VEHICLE,
			FakeExternalServices.VEHICLE_REPLY,
			TimeSpan.FromSeconds(4)
		);

		var result = app.CreateController<HomeController>()
			.Index(new RegistrationForm { Registration = "AB12CDE" });

		var redirect = result.ShouldBeOfType<RedirectToActionResult>();
		redirect.ActionName.ShouldBe("Vehicle");
		var quoteRequest = app.Query(db => db.QuoteRequests.Single());
		redirect.RouteValues!["id"].ShouldBe(quoteRequest.Id);
		quoteRequest.Registration.ShouldBe("AB12CDE");
		quoteRequest.VehicleLookupStatus.ShouldBe(VehicleLookupStatus.Pending);
	}

	[Fact]
	public void The_registration_number_is_saved_in_capitals_without_spaces() {
		app.CreateController<HomeController>()
			.Index(new RegistrationForm { Registration = "ab12 cde" });

		app.Query(db => db.QuoteRequests.Single()).Registration.ShouldBe("AB12CDE");
	}

	public void Dispose() => app.Dispose();
}