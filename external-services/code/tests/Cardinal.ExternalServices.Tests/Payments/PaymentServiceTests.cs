using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Cardinal.PaymentService;
using Microsoft.Extensions.DependencyInjection;
using static Cardinal.ExternalServices.Tests.HttpExtensions;

namespace Cardinal.ExternalServices.Tests.Payments;

public class PaymentServiceTests {
	private static readonly AuthenticationHeaderValue apiKey = new("Bearer", "cardinal-payments-demo-key");

	private static Task<ServiceHost> StartAsync(CallbackRecorder? callbacks = null) => ServiceHost.StartAsync(
		b => b.AddPayments(),
		a => a.MapPayments(),
		services: services => {
			if (callbacks is not null) services.AddHttpClient<CallbackSender>().ConfigurePrimaryHttpMessageHandler(() => callbacks);
		}
	);

	private static string SessionRequest(string? callbackUrl = null) => $$"""
		{
			"amount": 61234, "currency": "GBP", "description": "Aardvark Insurance: comprehensive cover for AB12CDE",
			"reference": "quote-123",
			"successUrl": "https://cardinal.example/payments/done?quote=123",
			"cancelUrl": "https://cardinal.example/payments/cancelled"{{(callbackUrl is null ? "" : $", \"callbackUrl\": \"{callbackUrl}\"")}}
		}
		""";

	private static async Task<JsonElement> CreateAsync(ServiceHost host, string? callbackUrl = null) {
		var response = await host.Client.SendAsync(HttpMethod.Post, "/v1/sessions", Json(SessionRequest(callbackUrl)), apiKey);
		response.StatusCode.ShouldBe(HttpStatusCode.Created);
		return await response.JsonAsync();
	}

	private static async Task<JsonElement> GetAsync(ServiceHost host, string id)
		=> await (await host.Client.SendAsync(HttpMethod.Get, $"/v1/sessions/{id}", authorization: apiKey)).JsonAsync();

	private static Task<HttpResponseMessage> ChooseAsync(ServiceHost host, string id, string action)
		=> host.Client.SendAsync(HttpMethod.Post, $"/pay/{id}", new FormUrlEncodedContent([new("action", action)]));

	[Fact]
	public async Task The_api_needs_the_api_key() {
		await using var host = await StartAsync();
		var response = await host.Client.SendAsync(HttpMethod.Post, "/v1/sessions", Json(SessionRequest()));
		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task A_new_session_is_open_with_a_payment_url() {
		await using var host = await StartAsync();
		var session = await CreateAsync(host);
		var id = session.GetProperty("id").GetString()!;
		id.ShouldStartWith("ps_");
		session.GetProperty("status").GetString().ShouldBe("open");
		session.GetProperty("amount").GetInt64().ShouldBe(61234);
		session.GetProperty("paymentUrl").GetString().ShouldBe($"http://localhost/pay/{id}");
		session.GetProperty("expiresAt").GetDateTimeOffset().ShouldBe(ServiceHost.Start.AddMinutes(30));
	}

	[Fact]
	public async Task The_payment_page_is_obviously_fake_and_asks_for_no_card_details() {
		await using var host = await StartAsync();
		var id = (await CreateAsync(host)).GetProperty("id").GetString();
		var html = await (await host.Client.SendAsync(HttpMethod.Get, $"/pay/{id}")).Content.ReadAsStringAsync(Cancel);
		html.ShouldContain("THIS IS A SIMULATION");
		html.ShouldContain("You are paying <strong>£612.34</strong>");
		html.ShouldNotContain("<input");
	}

	[Fact]
	public async Task Confirming_pays_and_sends_the_customer_back() {
		await using var host = await StartAsync();
		var id = (await CreateAsync(host)).GetProperty("id").GetString();
		var response = await ChooseAsync(host, id!, "confirm");
		response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
		response.Headers.Location!.ToString().ShouldBe($"https://cardinal.example/payments/done?quote=123&session_id={id}");

		var session = await GetAsync(host, id!);
		session.GetProperty("status").GetString().ShouldBe("paid");
		session.GetProperty("paymentReference").GetString().ShouldStartWith("pay_");
	}

	[Fact]
	public async Task Cancelling_sends_the_customer_to_the_cancel_url() {
		await using var host = await StartAsync();
		var id = (await CreateAsync(host)).GetProperty("id").GetString();
		var response = await ChooseAsync(host, id!, "cancel");
		response.Headers.Location!.ToString().ShouldBe($"https://cardinal.example/payments/cancelled?session_id={id}");
		(await GetAsync(host, id!)).GetProperty("status").GetString().ShouldBe("cancelled");
	}

	[Fact]
	public async Task A_session_expires_if_nobody_pays() {
		await using var host = await StartAsync();
		var id = (await CreateAsync(host)).GetProperty("id").GetString();
		host.Time.Advance(TimeSpan.FromMinutes(31));
		(await GetAsync(host, id!)).GetProperty("status").GetString().ShouldBe("expired");

		var response = await ChooseAsync(host, id!, "confirm");
		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		(await response.Content.ReadAsStringAsync(Cancel)).ShouldContain("expired");
	}

	[Fact]
	public async Task Only_a_paid_session_can_be_refunded() {
		await using var host = await StartAsync();
		var id = (await CreateAsync(host)).GetProperty("id").GetString();
		(await host.Client.SendAsync(HttpMethod.Post, $"/v1/sessions/{id}/refund", authorization: apiKey)).StatusCode.ShouldBe(HttpStatusCode.Conflict);

		await ChooseAsync(host, id!, "confirm");
		var refund = await host.Client.SendAsync(HttpMethod.Post, $"/v1/sessions/{id}/refund", authorization: apiKey);
		refund.StatusCode.ShouldBe(HttpStatusCode.OK);
		(await refund.JsonAsync()).GetProperty("status").GetString().ShouldBe("refunded");
	}

	[Fact]
	public async Task The_callback_url_is_told_when_a_session_is_paid() {
		var callbacks = new CallbackRecorder();
		await using var host = await StartAsync(callbacks);
		var id = (await CreateAsync(host, "https://cardinal.example/payments/callback")).GetProperty("id").GetString();
		await ChooseAsync(host, id!, "confirm");

		var (url, body) = await callbacks.Received.Task.WaitAsync(TimeSpan.FromSeconds(5), Cancel);
		url.ShouldBe("https://cardinal.example/payments/callback");
		var paymentEvent = JsonDocument.Parse(body).RootElement;
		paymentEvent.GetProperty("type").GetString().ShouldBe("session.paid");
		paymentEvent.GetProperty("session").GetProperty("id").GetString().ShouldBe(id);
	}

	[Fact]
	public async Task Invalid_sessions_get_a_validation_problem() {
		await using var host = await StartAsync();
		var response = await host.Client.SendAsync(HttpMethod.Post, "/v1/sessions", Json("""{ "amount": 0, "currency": "EUR", "successUrl": "/relative" }"""), apiKey);
		response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
		var errors = (await response.JsonAsync()).GetProperty("errors");
		errors.EnumerateObject().Select(e => e.Name).ShouldBe(["amount", "currency", "description", "successUrl", "cancelUrl"], ignoreOrder: true);
	}

	[Fact]
	public async Task The_api_can_be_made_to_fail_but_the_payment_page_cant() {
		await using var host = await StartAsync();
		var id = (await CreateAsync(host)).GetProperty("id").GetString();
		(await host.Client.SendAsync(HttpMethod.Get, $"/v1/sessions/{id}", authorization: apiKey, simulateFailure: "server-error"))
			.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
		(await host.Client.SendAsync(HttpMethod.Get, $"/pay/{id}", simulateFailure: "server-error"))
			.StatusCode.ShouldBe(HttpStatusCode.OK);
	}

	/// <summary>Stands in for the client's callback endpoint.</summary>
	private sealed class CallbackRecorder : HttpMessageHandler {
		public TaskCompletionSource<(string Url, string Body)> Received { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
			var body = await request.Content!.ReadAsStringAsync(cancellationToken);
			Received.TrySetResult((request.RequestUri!.ToString(), body));
			return new HttpResponseMessage(HttpStatusCode.OK);
		}
	}
}
