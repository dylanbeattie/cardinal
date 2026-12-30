using System.Net;
using Cardinal.Simulators.Aardvark;
using static Cardinal.ExternalServices.Tests.HttpExtensions;

namespace Cardinal.ExternalServices.Tests.Insurers;

public class AardvarkTests {
	private static readonly System.Net.Http.Headers.AuthenticationHeaderValue credentials = Basic("cardinal", "aardvark-demo-password");

	private static Task<ServiceHost> StartAsync() => ServiceHost.StartAsync(b => b.AddAardvark(), a => a.MapAardvark());

	public static string Request(string dateOfBirth = "1985-06-15", string licenceType = "FULL_UK", decimal value = 8000m,
		string cover = "COMPREHENSIVE", string startDate = "2027-01-01") => $$"""
		{
			"driver": {
				"title": "Ms", "firstName": "Alex", "lastName": "Example", "dateOfBirth": "{{dateOfBirth}}",
				"licenceType": "{{licenceType}}", "licenceHeldYears": 15, "noClaimsBonusYears": 5
			},
			"vehicle": {
				"registration": "AB12 CDE", "make": "FORD", "model": "FOCUS", "yearOfManufacture": 2018,
				"engineSizeLitres": 1.6, "fuelType": "PETROL", "value": {{value}}
			},
			"cover": { "type": "{{cover}}", "startDate": "{{startDate}}" }
		}
		""";

	private static Task<HttpResponseMessage> QuoteAsync(ServiceHost host, string request, System.Net.Http.Headers.AuthenticationHeaderValue? authorization = null)
		=> host.Client.SendAsync(HttpMethod.Post, "/api/v1/quotes", Json(request), authorization ?? credentials);

	[Fact]
	public async Task Requests_without_credentials_are_refused() {
		await using var host = await StartAsync();
		var response = await host.Client.SendAsync(HttpMethod.Post, "/api/v1/quotes", Json(Request()));
		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
		response.Headers.WwwAuthenticate.ToString().ShouldStartWith("Basic");
	}

	[Fact]
	public async Task Requests_with_the_wrong_password_are_refused() {
		await using var host = await StartAsync();
		var response = await QuoteAsync(host, Request(), Basic("cardinal", "guess"));
		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task A_valid_request_gets_a_quote() {
		await using var host = await StartAsync();
		var response = await QuoteAsync(host, Request());
		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		var quote = await response.JsonAsync();
		quote.GetProperty("status").GetString().ShouldBe("QUOTED");
		quote.GetProperty("quoteId").GetString().ShouldStartWith("AQ-");
		quote.GetProperty("annualPremium").GetDecimal().ShouldBeGreaterThan(150m);
		quote.GetProperty("currency").GetString().ShouldBe("GBP");
		quote.TryGetProperty("declineReason", out _).ShouldBeFalse();
	}

	[Fact]
	public async Task The_same_request_gets_the_same_price() {
		await using var host = await StartAsync();
		var first = await (await QuoteAsync(host, Request())).JsonAsync();
		var second = await (await QuoteAsync(host, Request())).JsonAsync();
		second.GetProperty("annualPremium").GetDecimal().ShouldBe(first.GetProperty("annualPremium").GetDecimal());
		second.GetProperty("quoteId").GetString().ShouldNotBe(first.GetProperty("quoteId").GetString());
	}

	[Theory]
	[InlineData("PROVISIONAL_UK", 8000, "PROVISIONAL_LICENCE")]
	[InlineData("FULL_UK", 90000, "VEHICLE_VALUE")]
	public async Task Some_proposals_are_declined_with_a_422(string licence, decimal value, string code) {
		await using var host = await StartAsync();
		var response = await QuoteAsync(host, Request(licenceType: licence, value: value));
		response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
		var quote = await response.JsonAsync();
		quote.GetProperty("status").GetString().ShouldBe("DECLINED");
		quote.GetProperty("declineCode").GetString().ShouldBe(code);
	}

	[Fact]
	public async Task Invalid_requests_get_a_validation_problem_naming_every_field() {
		await using var host = await StartAsync();
		var response = await QuoteAsync(host, Request(licenceType: "FULL", cover: "FULLY_COMP", startDate: "2026-01-01"));
		response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
		var errors = (await response.JsonAsync()).GetProperty("errors");
		errors.TryGetProperty("driver.licenceType", out _).ShouldBeTrue();
		errors.TryGetProperty("cover.type", out _).ShouldBeTrue();
		errors.TryGetProperty("cover.startDate", out _).ShouldBeTrue();
	}

	[Fact]
	public async Task A_quote_can_be_activated_and_retried_with_the_same_payment() {
		await using var host = await StartAsync();
		var quoteId = (await (await QuoteAsync(host, Request())).JsonAsync()).GetProperty("quoteId").GetString();

		var first = await host.Client.SendAsync(HttpMethod.Post, $"/api/v1/quotes/{quoteId}/activate", Json("""{ "paymentReference": "pay_1" }"""), credentials);
		first.StatusCode.ShouldBe(HttpStatusCode.Created);
		var policy = await first.JsonAsync();
		policy.GetProperty("policyNumber").GetString().ShouldStartWith("AP-");
		policy.GetProperty("startDate").GetString().ShouldBe("2027-01-01");
		policy.GetProperty("endDate").GetString().ShouldBe("2027-12-31");

		var retry = await host.Client.SendAsync(HttpMethod.Post, $"/api/v1/quotes/{quoteId}/activate", Json("""{ "paymentReference": "pay_1" }"""), credentials);
		retry.StatusCode.ShouldBe(HttpStatusCode.OK);
		(await retry.JsonAsync()).GetProperty("policyNumber").GetString().ShouldBe(policy.GetProperty("policyNumber").GetString());

		var other = await host.Client.SendAsync(HttpMethod.Post, $"/api/v1/quotes/{quoteId}/activate", Json("""{ "paymentReference": "pay_2" }"""), credentials);
		other.StatusCode.ShouldBe(HttpStatusCode.Conflict);

		var quote = await (await host.Client.SendAsync(HttpMethod.Get, $"/api/v1/quotes/{quoteId}", authorization: credentials)).JsonAsync();
		quote.GetProperty("policyNumber").GetString().ShouldBe(policy.GetProperty("policyNumber").GetString());
	}

	[Fact]
	public async Task An_expired_quote_cant_be_activated() {
		await using var host = await StartAsync();
		var quoteId = (await (await QuoteAsync(host, Request())).JsonAsync()).GetProperty("quoteId").GetString();
		host.Time.Advance(TimeSpan.FromDays(31));
		var response = await host.Client.SendAsync(HttpMethod.Post, $"/api/v1/quotes/{quoteId}/activate", Json("""{ "paymentReference": "pay_1" }"""), credentials);
		response.StatusCode.ShouldBe(HttpStatusCode.Gone);
	}

	[Fact]
	public async Task A_declined_quote_cant_be_activated() {
		await using var host = await StartAsync();
		var quoteId = (await (await QuoteAsync(host, Request(licenceType: "PROVISIONAL_UK"))).JsonAsync()).GetProperty("quoteId").GetString();
		var response = await host.Client.SendAsync(HttpMethod.Post, $"/api/v1/quotes/{quoteId}/activate", Json("""{ "paymentReference": "pay_1" }"""), credentials);
		response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
	}

	[Fact]
	public async Task Unknown_quotes_are_not_found() {
		await using var host = await StartAsync();
		var response = await host.Client.SendAsync(HttpMethod.Get, "/api/v1/quotes/AQ-NOPE", authorization: credentials);
		response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
	}

	[Fact]
	public async Task The_api_can_be_made_to_fail() {
		await using var host = await StartAsync();
		var response = await host.Client.SendAsync(HttpMethod.Post, "/api/v1/quotes", Json(Request()), credentials, simulateFailure: "server-error");
		response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
	}
}
