using System.Net;
using System.Text.Json;
using Cardinal.FailureSimulator;
using Microsoft.AspNetCore.Http;

namespace Cardinal.ExternalServices.Tests;

public class FailureSimulationMiddlewareTests {
	private static CancellationToken Cancel => TestContext.Current.CancellationToken;

	[Fact]
	public async Task With_no_failures_the_endpoint_responds_normally() {
		await using var service = await TestService.StartAsync();
		var response = await service.Client.GetAsync("/fail", Cancel);
		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		(await response.Content.ReadAsStringAsync(Cancel)).ShouldBe(TestService.BODY);
	}

	[Fact]
	public async Task A_server_error_is_a_500_with_problem_details() {
		await using var service = await TestService.StartAsync(new() { ServerErrorPercent = 100 });
		var response = await service.Client.GetAsync("/fail", Cancel);
		response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
		(response.Content.Headers.ContentType?.MediaType).ShouldBe("application/problem+json");
	}

	[Fact]
	public async Task Rate_limiting_is_a_429_with_retry_after() {
		await using var service = await TestService.StartAsync(new() { RateLimitedPercent = 100, RetryAfterSeconds = 42 });
		var response = await service.Client.GetAsync("/fail", Cancel);
		response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
		(response.Headers.RetryAfter?.Delta).ShouldBe(TimeSpan.FromSeconds(42));
	}

	[Fact]
	public async Task A_disconnect_sends_no_response() {
		await using var service = await TestService.StartAsync(new() { DisconnectPercent = 100 });
		await Should.ThrowAsync<Exception>(() => service.Client.GetAsync("/fail", Cancel));
	}

	[Fact]
	public async Task Garbage_is_the_real_response_cut_off_partway() {
		var dice = new ScriptedDice() { Between = (_, _) => 10 };
		await using var service = await TestService.StartAsync(new() { GarbagePercent = 100 }, dice);
		var response = await service.Client.GetAsync("/fail", Cancel);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		(response.Content.Headers.ContentType?.MediaType).ShouldBe("application/json");
		var body = await response.Content.ReadAsStringAsync(Cancel);
		body.ShouldBe(TestService.BODY[..10]);
		Should.Throw<JsonException>(() => JsonDocument.Parse(body));
	}

	[Fact]
	public async Task Endpoints_without_failure_simulation_never_fail() {
		await using var service = await TestService.StartAsync(new() { DisconnectPercent = 100, DelayPercent = 100 });
		var response = await service.Client.GetAsync("/safe", Cancel);
		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		(await response.Content.ReadAsStringAsync(Cancel)).ShouldBe(TestService.BODY);
	}

	[Theory]
	[InlineData("server-error", HttpStatusCode.InternalServerError)]
	[InlineData("rate-limited", HttpStatusCode.TooManyRequests)]
	[InlineData("garbage", HttpStatusCode.OK)]
	public async Task The_header_forces_a_failure(string value, HttpStatusCode expected) {
		await using var service = await TestService.StartAsync();
		var response = await service.Client.SendAsync(Forced(value), Cancel);
		response.StatusCode.ShouldBe(expected);
	}

	[Fact]
	public async Task The_header_can_force_a_disconnect() {
		await using var service = await TestService.StartAsync();
		await Should.ThrowAsync<Exception>(() => service.Client.SendAsync(Forced("disconnect"), Cancel));
	}

	[Fact]
	public async Task The_header_can_force_success() {
		await using var service = await TestService.StartAsync(new() { ServerErrorPercent = 100 });
		var response = await service.Client.SendAsync(Forced("none"), Cancel);
		response.StatusCode.ShouldBe(HttpStatusCode.OK);
	}

	[Fact]
	public async Task An_unknown_header_value_is_a_400() {
		await using var service = await TestService.StartAsync();
		var response = await service.Client.SendAsync(Forced("explode"), Cancel);
		response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
		(await response.Content.ReadAsStringAsync(Cancel)).ShouldContain("server-error");
	}

	[Fact]
	public async Task A_delayed_request_waits_for_the_delay() {
		var settings = new FailureSettings { DelayPercent = 100, MinDelayMilliseconds = 1000, MaxDelayMilliseconds = 1000 };
		await using var service = await TestService.StartAsync(settings);
		var request = service.Client.GetAsync("/fail", Cancel);

		service.Time.Advance(TimeSpan.FromMilliseconds(900));
		await Task.Delay(50, Cancel);
		request.IsCompleted.ShouldBeFalse();

		// The request might not have reached the delay yet, so keep moving time on until it finishes.
		for (var i = 0; i < 100 && !request.IsCompleted; i++) {
			service.Time.Advance(TimeSpan.FromMilliseconds(100));
			await Task.Delay(10, Cancel);
		}
		var response = await request;
		response.StatusCode.ShouldBe(HttpStatusCode.OK);
	}

	[Fact]
	public async Task A_service_can_write_failures_in_its_own_format() {
		await using var service = await TestService.StartAsync(responses: new PlainTextFailures());
		var response = await service.Client.SendAsync(Forced("server-error"), Cancel);
		response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
		(await response.Content.ReadAsStringAsync(Cancel)).ShouldBe("500 Internal Server Error: This failure was simulated.");
	}

	private sealed class PlainTextFailures : IFailureResponses {
		public IResult Failure(int statusCode, string title, string detail)
			=> Results.Text($"{statusCode} {title}: {detail}", statusCode: statusCode);
	}

	private static HttpRequestMessage Forced(string value) {
		var request = new HttpRequestMessage(HttpMethod.Get, "/fail");
		request.Headers.Add("X-Simulate-Failure", value);
		return request;
	}
}
