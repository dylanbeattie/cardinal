using System.Net.Http.Json;
using System.Net;
using System.Text.Json;
using Cardinal.FailureSimulator;

namespace Cardinal.ExternalServices.Tests;

public class FailureDashboardTests {
	static CancellationToken Cancel => TestContext.Current.CancellationToken;
	static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

	[Fact]
	public async Task The_page_shows_the_current_settings() {
		await using var service = await TestService.StartAsync(new() { ServerErrorPercent = 37 });
		var response = await service.Client.GetAsync("/failures", Cancel);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
		var html = await response.Content.ReadAsStringAsync(Cancel);
		Assert.Contains("""name="ServerErrorPercent" value="37" """, html);
	}

	[Fact]
	public async Task Posting_the_form_changes_the_settings() {
		await using var service = await TestService.StartAsync();
		var form = new FormUrlEncodedContent(new Dictionary<string, string> { ["ServerErrorPercent"] = "100" });
		var post = await service.Client.PostAsync("/failures", form, Cancel);

		Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
		Assert.Equal("/failures?saved=1", post.Headers.Location?.OriginalString);
		var response = await service.Client.GetAsync("/fail", Cancel);
		Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
	}

	[Fact]
	public async Task Posting_invalid_settings_shows_the_errors_and_changes_nothing() {
		await using var service = await TestService.StartAsync();
		var form = new FormUrlEncodedContent(new Dictionary<string, string> {
			["ServerErrorPercent"] = "150",
			["GarbagePercent"] = "lots"
		});
		var post = await service.Client.PostAsync("/failures", form, Cancel);

		Assert.Equal(HttpStatusCode.BadRequest, post.StatusCode);
		var html = await post.Content.ReadAsStringAsync(Cancel);
		Assert.Contains("Must be a whole number.", html);
		var response = await service.Client.GetAsync("/fail", Cancel);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	[Fact]
	public async Task The_settings_are_available_as_json() {
		await using var service = await TestService.StartAsync(new() { RateLimitedPercent = 12 });
		var settings = await service.Client.GetFromJsonAsync<FailureSettings>("/failures/settings", Json, Cancel);
		Assert.Equal(12, settings?.RateLimitedPercent);
	}

	[Fact]
	public async Task Putting_json_changes_the_settings() {
		await using var service = await TestService.StartAsync();
		var put = await service.Client.PutAsJsonAsync("/failures/settings", new FailureSettings { RateLimitedPercent = 100 }, Json, Cancel);

		Assert.Equal(HttpStatusCode.OK, put.StatusCode);
		var response = await service.Client.GetAsync("/fail", Cancel);
		Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
	}

	[Fact]
	public async Task Putting_invalid_json_settings_is_a_validation_problem() {
		await using var service = await TestService.StartAsync();
		var put = await service.Client.PutAsJsonAsync("/failures/settings", new FailureSettings { DelayPercent = 101 }, Json, Cancel);

		Assert.Equal(HttpStatusCode.BadRequest, put.StatusCode);
		Assert.Contains(nameof(FailureSettings.DelayPercent), await put.Content.ReadAsStringAsync(Cancel));
	}

	[Fact]
	public async Task Putting_something_that_isnt_json_is_a_400() {
		await using var service = await TestService.StartAsync();
		var put = await service.Client.PutAsync("/failures/settings", new StringContent("nope", null, "application/json"), Cancel);
		Assert.Equal(HttpStatusCode.BadRequest, put.StatusCode);
	}

	[Fact]
	public async Task The_dashboard_never_fails() {
		await using var service = await TestService.StartAsync(new() { DisconnectPercent = 100 });
		var response = await service.Client.GetAsync("/failures", Cancel);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}
}
