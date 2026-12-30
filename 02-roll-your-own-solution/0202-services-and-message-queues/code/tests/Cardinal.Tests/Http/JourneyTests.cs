using System.Net;
using System.Text.RegularExpressions;
using Cardinal.Messages;
using Cardinal.WebApp.Data;

namespace Cardinal.Tests.Http;

/// <summary>
/// Real HTTP requests, through routing, model binding, validation, the controllers and the views.
/// </summary>
public sealed partial class JourneyTests : IAsyncLifetime {
	private static readonly Dictionary<string, string> cover = new() {
		["CoverType"] = "Comprehensive",
		["NoClaimsYears"] = "5",
		["StartDate"] = DateTime.Today.AddDays(1).ToString("yyyy-MM-dd")
	};

	private readonly CardinalApp app = new();
	private readonly HttpClient browser;
	private string antiforgeryToken = "";

	public JourneyTests() {
		browser = app.CreateBrowser();
	}

	/// <summary>
	/// Every form has a hidden antiforgery token. One token works for all of them, so take it from
	/// the home page.
	/// </summary>
	public async ValueTask InitializeAsync()
		=> antiforgeryToken = TokenField().Match(await GetPage("/")).Groups[1].Value;

	private static CancellationToken Cancel => TestContext.Current.CancellationToken;

	[Fact]
	public async Task From_a_registration_number_to_a_policy() {
		(await GetPage("/")).ShouldContain("Registration number");

		var page = await Submit("/", new() { ["Registration"] = "AB12CDE" });
		await app.Receive(new VehicleFound(
			IdFrom(page),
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
		(await GetPage(page)).ShouldContain("2012 SEAT IBIZA");
		await app.Receive(new VehicleValued(IdFrom(page), 2125));

		page = await Submit(page, new() { ["EmailAddress"] = "alex@example.com" });
		(await GetPage(page)).ShouldContain("2,125");

		page = await Submit(page, new() { ["Value"] = "2125" });
		(await GetPage(page)).ShouldContain("Full UK (automatic only)");

		page = await Submit(page, new() {
			["Title"] = "Ms",
			["FirstName"] = "Alex",
			["LastName"] = "Example",
			["DateOfBirth"] = "1985-06-15",
			["LicenceType"] = "FullUk",
			["LicenceYears"] = "15"
		});
		(await GetPage(page)).ShouldContain("Get My Quotes");

		page = await Submit(page, cover);
		var quotes = await GetPage(page);
		quotes.ShouldContain("161.19");
		quotes.ShouldContain("207.52");
		quotes.ShouldContain("218.58");

		// The cheapest quote is first, and it's Bullfrog's.
		var buy = BuyForm().Match(quotes).Groups[1].Value;
		(await Submit(buy, [])).ShouldBe(FakeExternalServices.PAYMENT_PAGE);
		(await GetPage(buy.Replace("/start", "/complete?session_id=ps_1"))).ShouldContain("BFP1");
		(await GetPage(page)).ShouldContain("Policy BFP1");
	}

	[Fact]
	public async Task While_we_look_for_the_car_the_page_says_so() {
		var page = await Submit("/", new() { ["Registration"] = "AB12CDE" });

		(await GetPage(page)).ShouldContain("Finding your car");
		(await GetPage(page))
			.ShouldContain($"data-status-url=\"{page.Replace("/vehicle", "/status")}\"");
		(await GetPage(page.Replace("/vehicle", "/status"))).ShouldBe("""{"status":"Pending"}""");
		(await Submit(page, new() { ["EmailAddress"] = "alex@example.com" })).ShouldBe(page);
	}

	[Fact]
	public async Task A_bad_registration_number_gets_a_message() {
		var page = await Submit("/", new() { ["Registration"] = "AB12CDE" });

		await app.Receive(new VehicleNotRecognised(IdFrom(page)));

		(await GetPage(page)).ShouldContain("look like a UK registration number");
	}

	[Fact]
	public async Task If_the_lookup_fails_the_customer_can_try_again() {
		var page = await Submit("/", new() { ["Registration"] = "AB12CDE" });
		await app.Receive(new VehicleLookupFailed(IdFrom(page)));
		(await GetPage(page)).ShouldContain("Try Again");
		var tryAgain = TryAgainForm().Match(await GetPage(page)).Groups[1].Value;

		(await Submit(tryAgain, [])).ShouldBe(page);

		app.Bus.Messages.OfType<LookupVehicle>().Count().ShouldBe(2);
		(await GetPage(page)).ShouldContain("Finding your car");
	}

	[Fact]
	public async Task If_the_valuation_fails_the_customer_can_carry_on() {
		var id = app.SaveRequest(quoteRequest => {
			quoteRequest.ValuationStatus = ValuationStatus.Pending;
			quoteRequest.EstimatedValue = quoteRequest.Value = null;
		});
		(await GetPage($"/quote/{id}/value"))
			.ShouldContain($"data-status-url=\"/quote/{id}/valuation\"");

		await app.Receive(new VehicleValuationFailed(id));

		(await GetPage($"/quote/{id}/value")).ShouldContain("What do you think?");
		(await Submit($"/quote/{id}/value", new() { ["Value"] = "3000" }))
			.ShouldBe($"/quote/{id}/driver");
	}

	[Fact]
	public async Task Every_answer_is_required() {
		var response = await Post($"/quote/{app.SaveRequest()}/driver", []);

		var html = await response.Content.ReadAsStringAsync(Cancel);
		html.ShouldContain("Enter your first name.");
		html.ShouldContain("Enter your date of birth.");
	}

	[Theory]
	[InlineData(FakeExternalServices.AARDVARK_QUOTE)]
	[InlineData(FakeExternalServices.BULLFROG_QUOTE)]
	[InlineData(FakeExternalServices.CAPYBARA_QUOTE)]
	public async Task If_one_insurer_fails_the_customer_loses_every_quote(string url) {
		app.External.Post(url, "", HttpStatusCode.InternalServerError);
		var id = app.SaveRequest();

		var response = await Post($"/quote/{id}/cover", cover);

		response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
		(await response.Content.ReadAsStringAsync(Cancel)).ShouldContain("Sorry, something went wrong");
		app.QuotesFor(id).ShouldBeEmpty();
		app.Mail.Sent.ShouldBeEmpty();
	}

	[Fact]
	public async Task Clicking_twice_gets_every_quote_twice() {
		var id = app.SaveRequest();

		await Task.WhenAll(Submit($"/quote/{id}/cover", cover), Submit($"/quote/{id}/cover", cover));

		app.QuotesFor(id).Count.ShouldBe(6);
		app.Mail.Sent.Count.ShouldBe(2);
	}

	[Fact]
	public async Task If_activation_fails_after_payment_the_customer_gets_an_error() {
		app.External.Post(
			FakeExternalServices.AARDVARK_ACTIVATE,
			"",
			HttpStatusCode.InternalServerError
		);
		var id = app.SaveQuote("Aardvark", "AQ-1", quote => quote.PaymentSessionId = "ps_1");

		var response = await browser.GetAsync($"/payment/{id}/complete?session_id=ps_1", Cancel);

		response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
		(await response.Content.ReadAsStringAsync(Cancel)).ShouldContain("Sorry, something went wrong");
	}

	[Fact]
	public async Task Answers_too_long_for_the_database_are_rejected() {
		var id = app.SaveRequest();
		var tooLong = new string('x', 101);

		var response = await Post($"/quote/{id}/driver", new() {
			["Title"] = tooLong,
			["FirstName"] = tooLong,
			["LastName"] = tooLong,
			["DateOfBirth"] = "1985-06-15",
			["LicenceType"] = "FullUk",
			["LicenceYears"] = "15"
		});

		var html = await response.Content.ReadAsStringAsync(Cancel);
		html.ShouldContain("Choose your title from the list.");
		html.ShouldContain("Your first name can&#x27;t be more than 100 characters.");
		html.ShouldContain("Your last name can&#x27;t be more than 100 characters.");
		app.Query(db => db.QuoteRequests.Single()).FirstName.ShouldBe("Alex");
	}

	[Fact]
	public async Task The_error_page_hides_the_exception_behind_a_link() {
		app.External.Post(FakeExternalServices.AARDVARK_QUOTE, "", HttpStatusCode.InternalServerError);

		var response = await Post($"/quote/{app.SaveRequest()}/cover", cover);

		var html = await response.Content.ReadAsStringAsync(Cancel);
		html.ShouldContain("Please try again later.");
		var details = html[html.IndexOf("<details", StringComparison.Ordinal)..];
		details.ShouldContain("Show error details");
		details.ShouldContain("System.Net.Http.HttpRequestException");
		details.ShouldMatch(
			"<span class=\"our-code\">[^<]*GetAardvarkQuote[^<]*QuoteController.cs:line \\d+</span>"
		);
	}

	[Fact]
	public async Task An_unknown_page_has_no_error_details() {
		var response = await browser.GetAsync("/no-such-page", Cancel);

		response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
		var html = await response.Content.ReadAsStringAsync(Cancel);
		html.ShouldContain("Page not found");
		html.ShouldNotContain("<details");
	}

	[Fact]
	public async Task A_form_without_our_token_is_rejected() {
		var id = app.SaveRequest();

		var response = await browser.PostAsync(
			$"/quote/{id}/value",
			new FormUrlEncodedContent([new("Value", "1")]),
			Cancel
		);

		response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
		(await response.Content.ReadAsStringAsync(Cancel)).ShouldContain("Sorry, something went wrong");
		app.Query(db => db.QuoteRequests.Single()).Value.ShouldBe(2125);
	}

	private Task<HttpResponseMessage> Post(string url, Dictionary<string, string> form)
		=> browser.PostAsync(
			url,
			new FormUrlEncodedContent([.. form, new("__RequestVerificationToken", antiforgeryToken)]),
			Cancel
		);

	/// <summary>Submits a form, and returns the URL it redirects to.</summary>
	private async Task<string> Submit(string url, Dictionary<string, string> form) {
		var response = await Post(url, form);
		response.StatusCode.ShouldBe(
			HttpStatusCode.Redirect,
			await response.Content.ReadAsStringAsync(Cancel)
		);
		return response.Headers.Location!.ToString();
	}

	private static Guid IdFrom(string page) => Guid.Parse(page.Split('/')[2]);

	private async Task<string> GetPage(string url) {
		var response = await browser.GetAsync(url, Cancel);
		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		return await response.Content.ReadAsStringAsync(Cancel);
	}

	[GeneratedRegex("action=\"(/payment/[^\"]+/start)\"")]
	private static partial Regex BuyForm();

	[GeneratedRegex("action=\"([^\"]+/lookup)\"")]
	private static partial Regex TryAgainForm();

	[GeneratedRegex("name=\"__RequestVerificationToken\"[^>]* value=\"([^\"]+)\"")]
	private static partial Regex TokenField();

	public ValueTask DisposeAsync() {
		browser.Dispose();
		return app.DisposeAsync();
	}
}