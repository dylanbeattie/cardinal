using System.Net;
using System.Text.Json;
using System.Xml.Linq;
using Cardinal.WebApp.Controllers;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Models;
using Microsoft.AspNetCore.Mvc;

namespace Cardinal.WebApp.Tests.Controllers;

public sealed class QuoteControllerTests : IDisposable {
	private static readonly DateOnly tomorrow = DateOnly.FromDateTime(DateTime.Today).AddDays(1);

	private readonly CardinalApp app = new();

	[Fact]
	public void The_email_page_saves_the_address_and_values_the_car() {
		var id = app.SaveRequest(quoteRequest => quoteRequest.EstimatedValue = null);

		app.CreateController<QuoteController>()
			.Vehicle(id, new VehicleForm { EmailAddress = "sam@example.com" });

		var quoteRequest = app.Query(db => db.QuoteRequests.Single());
		quoteRequest.EmailAddress.ShouldBe("sam@example.com");
		quoteRequest.EstimatedValue.ShouldBe(2125);
		var sent = JsonDocument.Parse(
			app.External.RequestTo(FakeExternalServices.VALUATION).Body
		).RootElement;
		sent.GetProperty("make").GetString().ShouldBe("SEAT");
		sent.GetProperty("fuelType").GetString().ShouldBe("Petrol");
		sent.GetProperty("yearOfManufacture").GetInt32().ShouldBe(2012);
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
	public void Cover_must_start_in_the_next_60_days(int days) {
		var controller = app.CreateController<QuoteController>();
		var start = DateOnly.FromDateTime(DateTime.Today).AddDays(days);

		controller.Cover(app.SaveRequest(), new CoverForm {
			CoverType = CoverType.Comprehensive,
			NoClaimsYears = 5,
			StartDate = start
		});

		controller.ModelState.ShouldContainKey("StartDate");
		app.External.Requests.ShouldBeEmpty();
	}

	[Fact]
	public void Aardvark_gets_litres_pounds_and_basic_authentication() {
		GetQuotes(app.SaveRequest());

		var request = app.External.RequestTo(FakeExternalServices.AARDVARK_QUOTE);
		request.Authorization.ShouldBe("Basic Y2FyZGluYWw6YWFyZHZhcmstZGVtby1wYXNzd29yZA==");
		var body = JsonDocument.Parse(request.Body).RootElement;
		body.GetProperty("driver").GetProperty("licenceType").GetString().ShouldBe("FULL_UK");
		body.GetProperty("driver").GetProperty("dateOfBirth").GetString().ShouldBe("1985-06-15");
		body.GetProperty("vehicle").GetProperty("engineSizeLitres").GetDecimal().ShouldBe(1.2m);
		body.GetProperty("vehicle").GetProperty("value").GetDecimal().ShouldBe(2125);
		body.GetProperty("cover").GetProperty("type").GetString().ShouldBe("COMPREHENSIVE");
	}

	[Fact]
	public void Bullfrog_gets_cc_british_dates_and_a_bearer_token() {
		GetQuotes(app.SaveRequest());

		var request = app.External.RequestTo(FakeExternalServices.BULLFROG_QUOTE);
		request.Authorization.ShouldBe("Bearer bullfrog-demo-token");
		var body = XElement.Parse(request.Body);
		body.Element("Proposer")!.Element("DateOfBirth")!.Value.ShouldBe("15/06/1985");
		body.Element("Proposer")!.Element("LicenceCode")!.Value.ShouldBe("F");
		body.Element("Vehicle")!.Element("CC")!.Value.ShouldBe("1198");
		body.Element("Vehicle")!.Element("Value")!.Value.ShouldBe("2125");
		body.Element("Cover")!.Attribute("Code")!.Value.ShouldBe("C");
	}

	[Fact]
	public void Capybara_gets_months_pence_and_an_oauth_token() {
		GetQuotes(app.SaveRequest());

		app.External.RequestTo(FakeExternalServices.CAPYBARA_TOKEN).Body
			.ShouldBe(
				"grant_type=client_credentials&client_id=cardinal&client_secret=capybara-demo-secret"
			);
		var request = app.External.RequestTo(FakeExternalServices.CAPYBARA_QUOTE);
		request.Authorization.ShouldBe("Bearer capybara-token");
		var body = JsonDocument.Parse(request.Body).RootElement;
		body.GetProperty("policyholder").GetProperty("licence_held_months").GetInt32().ShouldBe(180);
		body.GetProperty("policyholder").GetProperty("licence_kind").GetString().ShouldBe("uk_full");
		body.GetProperty("vehicle").GetProperty("engine_capacity_cc").GetInt32().ShouldBe(1198);
		body.GetProperty("vehicle").GetProperty("value_minor").GetInt64().ShouldBe(212_500);
		body.GetProperty("cover").GetProperty("level").GetInt32().ShouldBe(1);
	}

	[Fact]
	public void Every_quote_is_saved_in_pounds() {
		var id = app.SaveRequest();

		GetQuotes(id);

		var quotes = app.QuotesFor(id).ToDictionary(quote => quote.Insurer);
		quotes.Count.ShouldBe(3);
		(quotes["Aardvark"].AnnualPremium, quotes["Aardvark"].Excess).ShouldBe((207.52m, 250m));
		(quotes["Bullfrog"].AnnualPremium, quotes["Bullfrog"].Excess).ShouldBe((161.19m, 300m));
		(quotes["Capybara"].AnnualPremium, quotes["Capybara"].Excess).ShouldBe((218.58m, 200m));
	}

	[Theory]
	[InlineData(FuelType.Petrol, "PETROL", "P", "petrol")]
	[InlineData(FuelType.Diesel, "DIESEL", "D", "diesel")]
	[InlineData(FuelType.Electric, "ELECTRIC", "E", "electric")]
	[InlineData(FuelType.Hybrid, "HYBRID", "H", "hybrid")]
	[InlineData(FuelType.Other, "OTHER", "O", "other")]
	public void Each_insurer_has_its_own_fuel_codes(
		FuelType fuel,
		string aardvark,
		string bullfrog,
		string capybara
	) {
		GetQuotes(app.SaveRequest(quoteRequest => {
			quoteRequest.FuelType = fuel;
			quoteRequest.EngineSizeInCc = null;
		}));

		var sent = app.External.RequestTo(FakeExternalServices.AARDVARK_QUOTE).Body;
		var json = JsonDocument.Parse(sent).RootElement.GetProperty("vehicle");
		json.GetProperty("fuelType").GetString().ShouldBe(aardvark);
		json.GetProperty("engineSizeLitres").GetDecimal().ShouldBe(0);
		var xml = XElement.Parse(app.External.RequestTo(FakeExternalServices.BULLFROG_QUOTE).Body)
			.Element("Vehicle")!;
		xml.Element("Fuel")!.Value.ShouldBe(bullfrog);
		xml.Element("CC")!.Value.ShouldBe("0");
		sent = app.External.RequestTo(FakeExternalServices.CAPYBARA_QUOTE).Body;
		json = JsonDocument.Parse(sent).RootElement.GetProperty("vehicle");
		json.GetProperty("fuel").GetString().ShouldBe(capybara);
		json.GetProperty("engine_capacity_cc").GetInt32().ShouldBe(0);
	}

	[Fact]
	public void Declines_are_saved_with_their_reasons() {
		app.External.Post(FakeExternalServices.AARDVARK_QUOTE,
			"""
			{
				"quoteId": "AQ-1", "status": "DECLINED",
				"declineCode": "PROVISIONAL_LICENCE", "declineReason": "No provisional licences."
			}
			""",
			HttpStatusCode.UnprocessableEntity);
		app.External.Get(FakeExternalServices.BULLFROG_POLL,
			"""
			<Response Status="DECLINED">
				<Reference>BF1</Reference>
				<DeclineCode>D01</DeclineCode>
				<DeclineReason>Under 21.</DeclineReason>
			</Response>
			""");
		app.External.Post(FakeExternalServices.CAPYBARA_QUOTE,
			"""
			{
				"data": {
					"id": "cq_1", "state": "declined",
					"decline": { "code": "too_young", "message": "Too young." }
				},
				"errors": []
			}
			""",
			HttpStatusCode.Created);
		var id = app.SaveRequest();

		GetQuotes(id);

		var quotes = app.QuotesFor(id);
		quotes.ShouldAllBe(quote => quote.AnnualPremium == null);
		quotes.Select(quote => quote.DeclineReason)
			.ShouldBe(["No provisional licences.", "Under 21.", "Too young."], ignoreOrder: true);
	}

	[Fact]
	public void Bullfrog_is_asked_again_until_its_quote_is_ready() {
		app.External.GetInTurn(FakeExternalServices.BULLFROG_POLL,
			"""<Response Status="PENDING"><Reference>BF1</Reference></Response>""",
			"""
			<Response Status="QUOTED">
				<Reference>BF1</Reference>
				<PremiumPence>16119</PremiumPence>
				<ExcessPence>30000</ExcessPence>
			</Response>
			""");
		var id = app.SaveRequest();

		GetQuotes(id);

		app.External.Requests
			.Count(request => request.Url == FakeExternalServices.BULLFROG_POLL)
			.ShouldBe(2);
		app.QuotesFor(id).ShouldContain(quote => quote.AnnualPremium == 161.19m);
	}

	[Fact]
	public void A_Bullfrog_error_is_an_exception_even_though_its_200_OK() {
		app.External.Post(
			FakeExternalServices.BULLFROG_QUOTE,
			"""<Response Status="ERROR"><Error Code="E102">Bad date.</Error></Response>"""
		);

		Should.Throw<InvalidOperationException>(() => GetQuotes(app.SaveRequest())).Message
			.ShouldContain("Bad date.");
	}

	[Fact]
	public void The_customer_gets_an_email_with_the_cheapest_quote_first() {
		var id = app.SaveRequest();

		GetQuotes(id);

		var (to, _, body) = app.Mail.Sent.ShouldHaveSingleItem();
		to.ShouldBe("alex@example.com");
		body.ShouldContain($"https://localhost/quote/{id}/quotes");
		body.ShouldContain("Bullfrog: £161.19 a year");
		body.IndexOf("Bullfrog", StringComparison.Ordinal)
			.ShouldBeLessThan(body.IndexOf("Aardvark", StringComparison.Ordinal));
	}

	[Fact]
	public void An_unknown_quote_is_not_found()
		=> app.CreateController<QuoteController>()
			.Quotes(Guid.NewGuid())
			.ShouldBeOfType<NotFoundResult>();

	private void GetQuotes(Guid id)
		=> app.CreateController<QuoteController>()
			.Cover(id, new CoverForm {
				CoverType = CoverType.Comprehensive,
				NoClaimsYears = 5,
				StartDate = tomorrow
			})
			.ShouldBeOfType<RedirectToActionResult>().ActionName.ShouldBe("Quotes");

	public void Dispose() => app.Dispose();
}