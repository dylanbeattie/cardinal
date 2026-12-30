using System.Net;
using System.Net.Http.Headers;
using Cardinal.Simulators.Capybara;
using static Cardinal.ExternalServices.Tests.HttpExtensions;

namespace Cardinal.ExternalServices.Tests.Insurers;

public class CapybaraTests {
	private static Task<ServiceHost> StartAsync() => ServiceHost.StartAsync(b => b.AddCapybara(), a => a.MapCapybara());

	public static string Request(string licence = "uk_full", int level = 1, int year = 2018, string startsAt = "2027-01-01T00:00:00Z") => $$"""
		{
			"policyholder": {
				"title": "Ms", "given_name": "Alex", "family_name": "Example", "birth_date": "1985-06-15",
				"licence_kind": "{{licence}}", "licence_held_months": 180, "no_claims_years": 5
			},
			"vehicle": {
				"registration_mark": "AB12CDE", "make": "FORD", "model": "FOCUS", "year_of_manufacture": {{year}},
				"engine_capacity_cc": 1598, "fuel": "petrol", "value_minor": 800000
			},
			"cover": { "level": {{level}}, "starts_at": "{{startsAt}}" }
		}
		""";

	private static FormUrlEncodedContent TokenRequest(string grantType = "client_credentials", string secret = "capybara-demo-secret") => new([
		new("grant_type", grantType),
		new("client_id", "cardinal"),
		new("client_secret", secret)
	]);

	private static async Task<AuthenticationHeaderValue> TokenAsync(ServiceHost host) {
		var response = await host.Client.SendAsync(HttpMethod.Post, "/oauth/token", TokenRequest());
		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		return new("Bearer", (await response.JsonAsync()).GetProperty("access_token").GetString());
	}

	private static async Task<HttpResponseMessage> QuoteAsync(ServiceHost host, string body)
		=> await host.Client.SendAsync(HttpMethod.Post, "/v2/quotations", Json(body), await TokenAsync(host));

	[Fact]
	public async Task A_client_gets_a_token_with_its_id_and_secret() {
		await using var host = await StartAsync();
		var response = await host.Client.SendAsync(HttpMethod.Post, "/oauth/token", TokenRequest());
		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		var token = await response.JsonAsync();
		token.GetProperty("token_type").GetString().ShouldBe("Bearer");
		token.GetProperty("expires_in").GetInt32().ShouldBe(3600);
		token.GetProperty("access_token").GetString().ShouldNotBeNullOrEmpty();
	}

	[Fact]
	public async Task A_client_can_authenticate_to_the_token_endpoint_with_http_basic() {
		await using var host = await StartAsync();
		var form = new FormUrlEncodedContent([new("grant_type", "client_credentials")]);
		var response = await host.Client.SendAsync(HttpMethod.Post, "/oauth/token", form, Basic("cardinal", "capybara-demo-secret"));
		response.StatusCode.ShouldBe(HttpStatusCode.OK);
	}

	[Theory]
	[InlineData("client_credentials", "wrong", HttpStatusCode.Unauthorized, "invalid_client")]
	[InlineData("password", "capybara-demo-secret", HttpStatusCode.BadRequest, "unsupported_grant_type")]
	public async Task Bad_token_requests_get_an_oauth_error(string grantType, string secret, HttpStatusCode status, string error) {
		await using var host = await StartAsync();
		var response = await host.Client.SendAsync(HttpMethod.Post, "/oauth/token", TokenRequest(grantType, secret));
		response.StatusCode.ShouldBe(status);
		(await response.JsonAsync()).GetProperty("error").GetString().ShouldBe(error);
	}

	[Fact]
	public async Task Quotations_need_a_token() {
		await using var host = await StartAsync();
		var response = await host.Client.SendAsync(HttpMethod.Post, "/v2/quotations", Json(Request()));
		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
		(await response.JsonAsync()).GetProperty("errors")[0].GetProperty("code").GetString().ShouldBe("unauthenticated");
	}

	[Fact]
	public async Task Tokens_expire() {
		await using var host = await StartAsync();
		var token = await TokenAsync(host);
		host.Time.Advance(TimeSpan.FromSeconds(3601));
		var response = await host.Client.SendAsync(HttpMethod.Post, "/v2/quotations", Json(Request()), token);
		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
		response.Headers.WwwAuthenticate.ToString().ShouldContain("invalid_token");
	}

	[Fact]
	public async Task A_valid_request_gets_a_quotation_in_an_envelope() {
		await using var host = await StartAsync();
		var response = await QuoteAsync(host, Request());
		response.StatusCode.ShouldBe(HttpStatusCode.Created);
		var body = await response.JsonAsync();
		body.GetProperty("errors").GetArrayLength().ShouldBe(0);
		var data = body.GetProperty("data");
		data.GetProperty("id").GetString().ShouldStartWith("cq_");
		data.GetProperty("state").GetString().ShouldBe("quoted");
		data.GetProperty("premium").GetProperty("amount_minor").GetInt64().ShouldBeGreaterThan(15000);
		data.GetProperty("premium").GetProperty("currency").GetString().ShouldBe("GBP");
		response.Headers.Location!.OriginalString.ShouldBe($"/v2/quotations/{data.GetProperty("id").GetString()}");
	}

	[Fact]
	public async Task Invalid_requests_get_a_422_listing_every_error() {
		await using var host = await StartAsync();
		var response = await QuoteAsync(host, Request(licence: "full", level: 7, startsAt: "2026-01-01T00:00:00Z"));
		response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
		var body = await response.JsonAsync();
		body.GetProperty("data").ValueKind.ShouldBe(System.Text.Json.JsonValueKind.Null);
		var fields = body.GetProperty("errors").EnumerateArray().Select(e => e.GetProperty("field").GetString()).ToList();
		fields.ShouldBe(["policyholder.licence_kind", "cover.level", "cover.starts_at"], ignoreOrder: true);
	}

	[Theory]
	[InlineData("uk_full", 3, 2018, "cover_not_offered")]
	[InlineData("international_full", 1, 2018, "international_licence")]
	[InlineData("uk_full", 1, 2001, "vehicle_too_old")]
	public async Task Some_proposals_are_declined(string licence, int level, int year, string code) {
		await using var host = await StartAsync();
		var data = (await (await QuoteAsync(host, Request(licence, level, year))).JsonAsync()).GetProperty("data");
		data.GetProperty("state").GetString().ShouldBe("declined");
		data.GetProperty("decline").GetProperty("code").GetString().ShouldBe(code);
	}

	[Fact]
	public async Task A_quotation_becomes_a_policy() {
		await using var host = await StartAsync();
		var token = await TokenAsync(host);
		var id = (await (await host.Client.SendAsync(HttpMethod.Post, "/v2/quotations", Json(Request()), token)).JsonAsync())
			.GetProperty("data").GetProperty("id").GetString();

		var created = await host.Client.SendAsync(HttpMethod.Post, $"/v2/quotations/{id}/policy", Json("""{ "payment_reference": "pay_1" }"""), token);
		created.StatusCode.ShouldBe(HttpStatusCode.Created);
		var policy = (await created.JsonAsync()).GetProperty("data");
		policy.GetProperty("policy_id").GetString().ShouldStartWith("cp_");
		policy.GetProperty("state").GetString().ShouldBe("active");

		var retry = await host.Client.SendAsync(HttpMethod.Post, $"/v2/quotations/{id}/policy", Json("""{ "payment_reference": "pay_1" }"""), token);
		retry.StatusCode.ShouldBe(HttpStatusCode.OK);

		var other = await host.Client.SendAsync(HttpMethod.Post, $"/v2/quotations/{id}/policy", Json("""{ "payment_reference": "pay_2" }"""), token);
		other.StatusCode.ShouldBe(HttpStatusCode.Conflict);
		(await other.JsonAsync()).GetProperty("errors")[0].GetProperty("code").GetString().ShouldBe("already_bound");

		var quotation = (await (await host.Client.SendAsync(HttpMethod.Get, $"/v2/quotations/{id}", authorization: token)).JsonAsync()).GetProperty("data");
		quotation.GetProperty("state").GetString().ShouldBe("bound");
	}

	[Fact]
	public async Task The_token_endpoint_can_be_made_to_fail() {
		await using var host = await StartAsync();
		var response = await host.Client.SendAsync(HttpMethod.Post, "/oauth/token", TokenRequest(), simulateFailure: "server-error");
		response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
	}
}
