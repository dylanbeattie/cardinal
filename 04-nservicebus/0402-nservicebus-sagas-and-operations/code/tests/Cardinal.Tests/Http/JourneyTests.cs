using System.Net;
using System.Text.RegularExpressions;
using Cardinal.Messages;
using Cardinal.WebApp.Data;
using Microsoft.EntityFrameworkCore;
using Cardinal.WebApp.Handlers;
using Cardinal.WebApp.Purchases;
using Cardinal.WebApp.Quotes;

namespace Cardinal.Tests.Http;

/// <summary>
/// Real HTTP requests, through routing, model binding, validation, the controllers and the views.
/// </summary>
public sealed partial class JourneyTests : IAsyncLifetime {
	private static readonly Dictionary<string, string> cover = new() {
		["RoundId"] = Guid.NewGuid().ToString(),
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
		var waiting = await GetPage(page);
		waiting.ShouldContain("Waiting for 3 of our 3 insurers.");
		waiting.ShouldContain($"data-list-url=\"{page.Replace("/quotes", "/quotelist")}\"");
		var round = app.Query(db => db.QuoteRounds.Single()).Id;
		await app.Receive(new QuoteReceived(round, "Aardvark", "AQ-1", 207.52m, 250));
		await app.Receive(new QuoteReceived(round, "Bullfrog", "BF1", 161.19m, 300));
		(await GetPage(page.Replace("/quotes", "/quotelist")))
			.ShouldContain("Waiting for 1 of our 3 insurers.");
		await app.Receive(new QuoteReceived(round, "Capybara", "cq_1", 218.58m, 200));
		var quotes = await GetPage(page);
		quotes.ShouldContain("161.19");
		quotes.ShouldContain("207.52");
		quotes.ShouldContain("218.58");

		// The cheapest quote is first, and it's Bullfrog's.
		var buy = BuyForm().Match(quotes).Groups[1].Value;
		(await Submit(buy, [])).ShouldBe(FakeExternalServices.PAYMENT_PAGE);
		var purchase = app.Query(db => db.Purchases.Single()).Id;
		var progress = await GetPage($"/purchase/{purchase}/progress");
		progress.ShouldContain("Checking your payment");
		progress.ShouldContain($"data-state-url=\"/purchase/{purchase}/state\"");
		await app.Receive(new UpdatePurchase(purchase, PurchaseState.Activating, "pay_1", null));
		(await GetPage($"/purchase/{purchase}/progress")).ShouldContain("Setting up your policy");
		(await GetPage($"/purchase/{purchase}/state")).ShouldBe("""{"state":"Activating"}""");
		await app.Receive(
			new UpdatePurchase(purchase, PurchaseState.Completed, "pay_1", "BFP1")
		);
		(await GetPage($"/purchase/{purchase}/progress")).ShouldContain("BFP1");
		(await GetPage(page)).ShouldContain("Policy BFP1");
	}

	[Fact]
	public async Task Every_insurer_is_on_the_quotes_page_until_they_answer_or_run_out_of_time() {
		var round = app.SaveRound();
		var list = $"/quote/{round.QuoteRequestId}/quotelist";
		(await GetRows(list)).ShouldBe([
			"Aardvark Waiting for an answer",
			"Bullfrog Waiting for an answer",
			"Capybara Waiting for an answer"
		]);

		await app.Receive(new QuoteReceived(round.Id, "Capybara", "cq_1", 218.58m, 200));
		await app.Receive(new QuoteDeclined(round.Id, "Bullfrog", "Under 21."));
		(await GetRows(list)).ShouldBe([
			"Aardvark Waiting for an answer",
			"Bullfrog No quote. Under 21.",
			"Capybara £218.58 £200.00 Buy This Policy"
		]);

		app.Query(db => db.QuoteRounds.ExecuteUpdate(
			rounds => rounds.SetProperty(r => r.CompletedAt, DateTime.UtcNow)
		));
		(await GetRows(list)).ShouldBe([
			"Capybara £218.58 £200.00 Buy This Policy",
			"Aardvark Sorry, they didn't answer in time.",
			"Bullfrog No quote. Under 21."
		]);

		await app.Receive(new QuoteReceived(round.Id, "Aardvark", "AQ-1", 207.52m, 250));
		(await GetRows(list))[0].ShouldBe("Aardvark £207.52 £250.00 Buy This Policy");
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
		await app.Receive(new StopWaitingForVehicle(IdFrom(page)));
		(await GetPage(page)).ShouldContain("Try Again");
		var tryAgain = TryAgainForm().Match(await GetPage(page)).Groups[1].Value;

		(await Submit(tryAgain, [])).ShouldBe(page);

		app.Bus.Messages.OfType<LookupVehicle>().Count().ShouldBe(2);
		(await GetPage(page)).ShouldContain("Finding your car");
	}

	[Fact]
	public async Task A_car_thats_found_too_late_is_still_found() {
		var page = await Submit("/", new() { ["Registration"] = "AB12CDE" });
		await app.Receive(new StopWaitingForVehicle(IdFrom(page)));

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
	}

	[Fact]
	public async Task If_the_valuation_fails_the_customer_can_carry_on() {
		var id = app.SaveRequest(quoteRequest => {
			quoteRequest.ValuationStatus = ValuationStatus.Pending;
			quoteRequest.EstimatedValue = quoteRequest.Value = null;
		});
		(await GetPage($"/quote/{id}/value"))
			.ShouldContain($"data-status-url=\"/quote/{id}/valuation\"");

		await app.Receive(new StopWaitingForValuation(id));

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

	[Fact]
	public async Task Clicking_twice_asks_every_insurer_once() {
		var id = app.SaveRequest();

		var first = await Submit($"/quote/{id}/cover", cover);
		var second = await Submit($"/quote/{id}/cover", cover);

		second.ShouldBe(first);
		app.Bus.Messages.OfType<GetQuotes>().ShouldHaveSingleItem();
	}

	[Fact]
	public async Task Going_back_and_changing_an_answer_asks_again() {
		var url = $"/quote/{app.SaveRequest()}/cover";

		await Submit(url, cover);
		await Submit(url, new(cover) { ["NoClaimsYears"] = "3" });

		app.Bus.Messages
			.OfType<GetQuotes>()
			.Select(message => message.Details.Cover.NoClaimsYears)
			.ShouldBe([5, 3]);
	}

	[Fact]
	public async Task Every_cover_form_is_a_new_round() {
		var url = $"/quote/{app.SaveRequest()}/cover";

		RoundIdField()
			.Match(await GetPage(url)).Groups[1].Value
			.ShouldNotBe(RoundIdField().Match(await GetPage(url)).Groups[1].Value);
	}

	[Theory]
	[InlineData(PurchaseState.Refunding, "refunding your payment")]
	[InlineData(PurchaseState.Refunded, "refunded your payment")]
	[InlineData(PurchaseState.Cancelled, "We haven't taken any money")]
	public async Task The_customer_is_told_when_they_arent_insured(
		PurchaseState state,
		string expected
	)
		=> (await GetPage($"/purchase/{app.SavePurchase(state)}/progress")).ShouldContain(expected);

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
		app.External.Post(FakeExternalServices.PAYMENT_CREATE, "", HttpStatusCode.InternalServerError);

		var response = await Post($"/quote/{app.SaveQuote("Aardvark", "AQ-1")}/buy", []);

		var html = await response.Content.ReadAsStringAsync(Cancel);
		html.ShouldContain("Please try again later.");
		var details = html[html.IndexOf("<details", StringComparison.Ordinal)..];
		details.ShouldContain("Show error details");
		details.ShouldContain("System.Net.Http.HttpRequestException");
		details.ShouldMatch(
			"<span class=\"our-code\">[^<]*Buy[^<]*PurchaseController.cs:line \\d+</span>"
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

	/// <summary>The text of each row in the table of quotes, without the HTML.</summary>
	private async Task<string[]> GetRows(string url)
		=> [
			.. (await GetPage(url)).Split("<tr>").Skip(2).Select(row => {
				var text = WebUtility.HtmlDecode(Tags().Replace(row.Split("</tr>")[0], " "));
				return string.Join(' ', text.Split(default(char[]), StringSplitOptions.RemoveEmptyEntries));
			})
		];

	private async Task<string> GetPage(string url) {
		var response = await browser.GetAsync(url, Cancel);
		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		return await response.Content.ReadAsStringAsync(Cancel);
	}

	[GeneratedRegex("<[^>]+>")]
	private static partial Regex Tags();

	[GeneratedRegex("action=\"(/quote/[^\"]+/buy)\"")]
	private static partial Regex BuyForm();

	[GeneratedRegex("name=\"RoundId\"[^>]* value=\"([^\"]+)\"")]
	private static partial Regex RoundIdField();

	[GeneratedRegex("action=\"([^\"]+/lookup)\"")]
	private static partial Regex TryAgainForm();

	[GeneratedRegex("name=\"__RequestVerificationToken\"[^>]* value=\"([^\"]+)\"")]
	private static partial Regex TokenField();

	public ValueTask DisposeAsync() {
		browser.Dispose();
		return app.DisposeAsync();
	}
}