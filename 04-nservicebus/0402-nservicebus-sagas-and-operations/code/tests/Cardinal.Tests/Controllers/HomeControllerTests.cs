using Cardinal.Messages;
using Cardinal.WebApp.Controllers;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Handlers;
using Cardinal.WebApp.Models;
using Microsoft.AspNetCore.Mvc;

namespace Cardinal.Tests.Controllers;

public sealed class HomeControllerTests : IDisposable {
	private readonly CardinalApp app = new();

	[Fact]
	public async Task A_registration_number_is_saved_and_somebody_is_asked_to_look_it_up() {
		var result = await app.CreateController<HomeController>()
			.Index(new RegistrationForm { Registration = "AB12CDE" });

		var redirect = result.ShouldBeOfType<RedirectToActionResult>();
		redirect.ActionName.ShouldBe("Vehicle");
		var quoteRequest = app.Query(db => db.QuoteRequests.Single());
		redirect.RouteValues!["id"].ShouldBe(quoteRequest.Id);
		quoteRequest.VehicleLookupStatus.ShouldBe(VehicleLookupStatus.Pending);
		app.Bus.Messages.ShouldHaveSingleItem().ShouldBe(new LookupVehicle(quoteRequest.Id, "AB12CDE"));
		app.Bus.Later.ShouldHaveSingleItem().ShouldBe(new StopWaitingForVehicle(quoteRequest.Id));
	}

	[Fact]
	public async Task The_registration_number_is_saved_in_capitals_without_spaces() {
		await app.CreateController<HomeController>()
			.Index(new RegistrationForm { Registration = "ab12 cde" });

		app.Query(db => db.QuoteRequests.Single()).Registration.ShouldBe("AB12CDE");
	}

	public void Dispose() => app.Dispose();
}