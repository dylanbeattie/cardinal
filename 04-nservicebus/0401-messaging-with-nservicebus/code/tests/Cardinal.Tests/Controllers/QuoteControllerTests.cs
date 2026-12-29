using Cardinal.Messages;
using Cardinal.WebApp.Controllers;
using Cardinal.WebApp.Messaging;
using Cardinal.WebApp.Models;
using Microsoft.AspNetCore.Mvc;

namespace Cardinal.Tests.Controllers;

public sealed class QuoteControllerTests : IDisposable {
	private static readonly DateOnly tomorrow = DateOnly.FromDateTime(DateTime.Today).AddDays(1);

	private readonly CardinalApp app = new();

	[Fact]
	public void The_email_page_saves_the_address() {
		var id = app.SaveRequest();

		app.CreateController<QuoteController>()
			.Vehicle(id, new VehicleForm { EmailAddress = "sam@example.com" });

		app.Query(db => db.QuoteRequests.Single()).EmailAddress.ShouldBe("sam@example.com");
	}

	[Fact]
	public void The_customer_can_correct_the_value() {
		var id = app.SaveRequest();

		app.CreateController<QuoteController>().Value(id, new ValueForm { Value = 3000 });

		app.Query(db => db.QuoteRequests.Single()).Value.ShouldBe(3000);
	}

	[Theory]
	[InlineData(0, true)] // 16 today
	[InlineData(1, false)] // 16 tomorrow
	public void Drivers_must_be_at_least_16(int days, bool allowed) {
		var controller = app.CreateController<QuoteController>();
		var dateOfBirth = DateOnly.FromDateTime(DateTime.Today).AddYears(-16).AddDays(days);

		controller.Driver(app.SaveRequest(), new DriverForm { DateOfBirth = dateOfBirth });

		controller.ModelState.IsValid.ShouldBe(allowed);
		app.Query(db => db.QuoteRequests.Single()).DateOfBirth
			.ShouldBe(allowed ? dateOfBirth : new(1985, 6, 15));
	}

	[Theory]
	[InlineData(-1)]
	[InlineData(61)]
	public async Task Cover_must_start_in_the_next_60_days(int days) {
		var controller = app.CreateController<QuoteController>();
		var start = DateOnly.FromDateTime(DateTime.Today).AddDays(days);

		await controller.Cover(app.SaveRequest(), new CoverForm {
			RoundId = Guid.NewGuid(),
			CoverType = CoverType.Comprehensive,
			NoClaimsYears = 5,
			StartDate = start
		});

		controller.ModelState.ShouldContainKey("StartDate");
		app.Bus.Messages.ShouldBeEmpty();
	}

	[Fact]
	public async Task Asking_for_quotes_publishes_everything_the_insurers_need() {
		var id = app.SaveRequest();

		var result = await app.CreateController<QuoteController>()
			.Cover(id, new CoverForm {
				RoundId = Guid.NewGuid(),
				CoverType = CoverType.Comprehensive,
				NoClaimsYears = 5,
				StartDate = tomorrow
			});

		result.ShouldBeOfType<RedirectToActionResult>().ActionName.ShouldBe("Quotes");
		var round = app.Query(db => db.QuoteRounds.Single());
		round.QuoteRequestId.ShouldBe(id);
		round.InsurersAsked.ShouldBe(["Aardvark", "Bullfrog", "Capybara"]);
		app.Bus.Later.ShouldHaveSingleItem().ShouldBe(new StopWaitingForQuotes(round.Id));
		app.Bus.Messages.ShouldHaveSingleItem().ShouldBe(new QuoteRequested(round.Id,
			new("AB12CDE", "SEAT", "IBIZA", FuelType.Petrol, 2012, 1198, 2125),
			new("Ms", "Alex", "Example", new(1985, 6, 15), LicenceType.FullUk, 15),
			new(CoverType.Comprehensive, 5, tomorrow)));
	}

	[Fact]
	public void Before_there_are_any_quotes_the_customer_has_to_choose_their_cover()
		=> app.CreateController<QuoteController>()
			.Quotes(app.SaveRequest())
			.ShouldBeOfType<RedirectToActionResult>().ActionName
			.ShouldBe("Cover");

	[Fact]
	public void An_unknown_quote_is_not_found()
		=> app.CreateController<QuoteController>()
			.Quotes(Guid.NewGuid())
			.ShouldBeOfType<NotFoundResult>();

	public void Dispose() => app.Dispose();
}