using System.Net.Http.Json;
using System.Net;
using System.Text.Json;
using Cardinal.FailureSimulator;

namespace Cardinal.ExternalServices.Tests;

public class FailureDashboardTests {
	private static CancellationToken Cancel => TestContext.Current.CancellationToken;
	private static readonly JsonSerializerOptions json = new(JsonSerializerDefaults.Web);

	[Fact]
	public async Task The_page_shows_the_current_settings() {
		await using var service = await TestService.StartAsync(new() { ServerErrorPercent = 37 });
		var response = await service.Client.GetAsync("/failures", Cancel);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		(response.Content.Headers.ContentType?.MediaType).ShouldBe("text/html");
		var html = await response.Content.ReadAsStringAsync(Cancel);
		html.ShouldContain("""name="ServerErrorPercent" value="37" """);
	}

	[Fact]
	public async Task Posting_the_form_changes_the_settings() {
		await using var service = await TestService.StartAsync();
		var form = new FormUrlEncodedContent(new Dictionary<string, string> { ["ServerErrorPercent"] = "100" });
		var post = await service.Client.PostAsync("/failures", form, Cancel);

		post.StatusCode.ShouldBe(HttpStatusCode.Redirect);
		(post.Headers.Location?.OriginalString).ShouldBe("/failures?saved=1");
		var response = await service.Client.GetAsync("/fail", Cancel);
		response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
	}

	[Fact]
	public async Task Posting_invalid_settings_shows_the_errors_and_changes_nothing() {
		await using var service = await TestService.StartAsync();
		var form = new FormUrlEncodedContent(new Dictionary<string, string> {
			["ServerErrorPercent"] = "150",
			["GarbagePercent"] = "lots"
		});
		var post = await service.Client.PostAsync("/failures", form, Cancel);

		post.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
		var html = await post.Content.ReadAsStringAsync(Cancel);
		html.ShouldContain("Must be a whole number.");
		var response = await service.Client.GetAsync("/fail", Cancel);
		response.StatusCode.ShouldBe(HttpStatusCode.OK);
	}

	[Fact]
	public async Task The_settings_are_available_as_json() {
		await using var service = await TestService.StartAsync(new() { RateLimitedPercent = 12 });
		var settings = await service.Client.GetFromJsonAsync<FailureSettings>("/failures/settings", json, Cancel);
		(settings?.RateLimitedPercent).ShouldBe(12);
	}

	[Fact]
	public async Task Putting_json_changes_the_settings() {
		await using var service = await TestService.StartAsync();
		var put = await service.Client.PutAsJsonAsync("/failures/settings", new FailureSettings { RateLimitedPercent = 100 }, json, Cancel);

		put.StatusCode.ShouldBe(HttpStatusCode.OK);
		var response = await service.Client.GetAsync("/fail", Cancel);
		response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
	}

	[Fact]
	public async Task Putting_invalid_json_settings_is_a_validation_problem() {
		await using var service = await TestService.StartAsync();
		var put = await service.Client.PutAsJsonAsync("/failures/settings", new FailureSettings { DelayPercent = 101 }, json, Cancel);

		put.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
		(await put.Content.ReadAsStringAsync(Cancel)).ShouldContain(nameof(FailureSettings.DelayPercent));
	}

	[Fact]
	public async Task Putting_something_that_isnt_json_is_a_400() {
		await using var service = await TestService.StartAsync();
		var put = await service.Client.PutAsync("/failures/settings", new StringContent("nope", null, "application/json"), Cancel);
		put.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
	}

	[Fact]
	public async Task The_dashboard_never_fails() {
		await using var service = await TestService.StartAsync(new() { DisconnectPercent = 100 });
		var response = await service.Client.GetAsync("/failures", Cancel);
		response.StatusCode.ShouldBe(HttpStatusCode.OK);
	}
}
