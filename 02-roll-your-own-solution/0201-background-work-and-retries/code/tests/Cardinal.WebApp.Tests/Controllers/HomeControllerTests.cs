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
		var request = app.Query(db => db.QuoteRequests.Single());
		redirect.RouteValues!["id"].ShouldBe(request.Id);
		request.Registration.ShouldBe("AB12CDE");
		request.VehicleLookupStatus.ShouldBe(VehicleLookupStatus.Pending);
	}

	public void Dispose() => app.Dispose();
}