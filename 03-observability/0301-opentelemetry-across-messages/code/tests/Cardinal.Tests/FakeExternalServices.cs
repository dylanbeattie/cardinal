using System.Net;
using JustEat.HttpClientInterception;

namespace Cardinal.Tests;

/// <summary>
/// Stands in for all six external services. Every service starts out working; a test replaces the
/// replies it's interested in. A request to any other URL throws an exception.
/// </summary>
internal sealed class FakeExternalServices {
	public const string VEHICLE = "http://localhost:5236/v1/trade/vehicles/registration/AB12CDE";
	public const string VALUATION = "http://localhost:5237/v1/valuations";
	public const string AARDVARK_QUOTE = "http://localhost:5238/api/v1/quotes";
	public const string AARDVARK_ACTIVATE = "http://localhost:5238/api/v1/quotes/AQ-1/activate";
	public const string BULLFROG_QUOTE = "http://localhost:5239/quotes";
	public const string BULLFROG_POLL = "http://localhost:5239/quotes/BF1";
	public const string BULLFROG_BIND = "http://localhost:5239/quotes/BF1/bind";
	public const string CAPYBARA_TOKEN = "http://localhost:5240/oauth/token";
	public const string CAPYBARA_QUOTE = "http://localhost:5240/v2/quotations";
	public const string CAPYBARA_POLICY = "http://localhost:5240/v2/quotations/cq_1/policy";
	public const string PAYMENT_CREATE = "http://localhost:5241/v1/sessions";
	public const string PAYMENT_CHECK = "http://localhost:5241/v1/sessions/ps_1";
	public const string PAYMENT_REFUND = "http://localhost:5241/v1/sessions/ps_1/refund";
	public const string PAYMENT_PAGE = "http://localhost:5241/pay/ps_1";

	public const string VEHICLE_REPLY = """
		{
			"registration": "AB12CDE",
			"make": "SEAT",
			"model": "IBIZA",
			"primaryColour": "Black",
			"fuelType": "Petrol",
			"engineSize": "1198",
			"manufactureDate": "2012-05-14",
			"bodyType": "Hatchback",
			"transmission": "Manual",
			"motTests": []
		}
		""";

	public HttpClientInterceptorOptions Http { get; } = new() { ThrowOnMissingRegistration = true };

	/// <summary>Every request the app has sent, in order.</summary>
	public List<SentRequest> Requests { get; } = [];

	public FakeExternalServices() {
		Get(VEHICLE, VEHICLE_REPLY);
		Post(VALUATION, """{ "estimatedValue": 2125, "lowValue": 1875, "highValue": 2325 }""");

		Post(AARDVARK_QUOTE, """
			{
				"quoteId": "AQ-1", "status": "QUOTED",
				"annualPremium": 207.52, "compulsoryExcess": 250
			}
			""");
		Post(
			AARDVARK_ACTIVATE,
			"""{ "policyNumber": "AP-1", "status": "ACTIVE" }""",
			HttpStatusCode.Created
		);

		Post(
			BULLFROG_QUOTE,
			"""<Response Status="ACCEPTED"><Reference>BF1</Reference></Response>""",
			HttpStatusCode.Accepted
		);
		Get(BULLFROG_POLL, """
			<Response Status="QUOTED">
				<Reference>BF1</Reference>
				<PremiumPence>16119</PremiumPence>
				<ExcessPence>30000</ExcessPence>
			</Response>
			""");
		Post(BULLFROG_BIND, """
			<Response Status="BOUND">
				<Reference>BF1</Reference>
				<PolicyNumber>BFP1</PolicyNumber>
			</Response>
			""");

		Post(
			CAPYBARA_TOKEN,
			"""{ "access_token": "capybara-token", "token_type": "Bearer", "expires_in": 3600 }"""
		);
		Post(CAPYBARA_QUOTE, """
			{
				"data": {
					"id": "cq_1", "state": "quoted",
					"premium": { "amount_minor": 21858, "currency": "GBP" },
					"excess": { "amount_minor": 20000, "currency": "GBP" }
				},
				"errors": []
			}
			""", HttpStatusCode.Created);
		Post(
			CAPYBARA_POLICY,
			"""{ "data": { "policy_id": "cp_1", "state": "active" }, "errors": [] }""",
			HttpStatusCode.Created
		);

		Post(
			PAYMENT_CREATE,
			$$"""{ "id": "ps_1", "status": "open", "paymentUrl": "{{PAYMENT_PAGE}}" }""",
			HttpStatusCode.Created
		);
		Get(PAYMENT_CHECK, $$"""
			{
				"id": "ps_1", "status": "paid",
				"paymentUrl": "{{PAYMENT_PAGE}}", "paymentReference": "pay_1"
			}
			""");
		Post(PAYMENT_REFUND, """{ "id": "ps_1", "status": "refunded", "paymentReference": "pay_1" }""");
	}

	public void Get(string url, string body, HttpStatusCode status = HttpStatusCode.OK)
		=> Reply(HttpMethod.Get, url, () => body, status);

	/// <summary>Replies with each body in turn, then keeps repeating the last one.</summary>
	public void GetInTurn(string url, params string[] bodies) {
		var next = 0;
		Reply(
			HttpMethod.Get,
			url,
			() => bodies[Math.Min(next++, bodies.Length - 1)],
			HttpStatusCode.OK
		);
	}

	/// <summary>Takes this long to reply to every request.</summary>
	public void GetSlowly(string url, string body, TimeSpan delay)
		=> Reply(HttpMethod.Get, url, () => body, HttpStatusCode.OK, delay);

	public void Post(string url, string body, HttpStatusCode status = HttpStatusCode.OK)
		=> Reply(HttpMethod.Post, url, () => body, status);

	public SentRequest RequestTo(string url) => Requests.Single(request => request.Url == url);

	private void Reply(
		HttpMethod method,
		string url,
		Func<string> body,
		HttpStatusCode status,
		TimeSpan delay = default
	)
		=> new HttpRequestInterceptionBuilder()
			.Requests().ForMethod(method).ForUrl(url)
			.Responds().WithStatus(status).WithContent(() => System.Text.Encoding.UTF8.GetBytes(body()))
			.WithInterceptionCallback(async (request, cancel) => {
				Record(request);
				await Task.Delay(delay, cancel);
			})
			.RegisterWith(Http);

	private void Record(HttpRequestMessage request) {
		var body = request.Content is null
			? ""
			: new StreamReader(request.Content.ReadAsStream()).ReadToEnd();
		lock (Requests) Requests.Add(new(
			request.RequestUri!.ToString(),
			request.Headers.Authorization?.ToString(),
			body
		));
	}
}

internal sealed record SentRequest(string Url, string? Authorization, string Body);