using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace Cardinal.ExternalServices.Tests;

/// <summary>
/// One of the real services, running in memory, with a fake clock. Each service's Add and Map methods
/// are the same ones its Program.cs calls.
/// </summary>
sealed class ServiceHost : IAsyncDisposable {
	/// <summary>When every test starts: 09:00 UTC on 15 December 2026.</summary>
	public static readonly DateTimeOffset Start = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);

	public static readonly DateOnly Today = DateOnly.FromDateTime(Start.UtcDateTime);

	private readonly WebApplication app;

	public HttpClient Client { get; }
	public FakeTimeProvider Time { get; }

	private ServiceHost(WebApplication app, FakeTimeProvider time) {
		this.app = app;
		Time = time;
		Client = app.GetTestClient();
	}

	public static async Task<ServiceHost> StartAsync(
		Func<WebApplicationBuilder, WebApplicationBuilder> add,
		Func<WebApplication, WebApplication> map,
		Dictionary<string, string?>? configuration = null,
		Action<IServiceCollection>? services = null
	) {
		var builder = WebApplication.CreateSlimBuilder();
		builder.WebHost.UseTestServer();
		builder.Logging.ClearProviders();
		builder.Configuration.AddInMemoryCollection(configuration ?? []);
		var time = new FakeTimeProvider(Start);
		builder.Services.AddSingleton<TimeProvider>(time);
		add(builder);
		// Like the AOT build, the service gets no reflection-based JSON: every message it reads or
		// writes must be in its own source-generated context.
		builder.Services.ConfigureHttpJsonOptions(options => {
			var chain = options.SerializerOptions.TypeInfoResolverChain;
			for (var i = chain.Count - 1; i >= 0; i--) {
				if (chain[i] is DefaultJsonTypeInfoResolver) chain.RemoveAt(i);
			}
		});
		services?.Invoke(builder.Services);

		var app = builder.Build();
		map(app);
		await app.StartAsync(TestContext.Current.CancellationToken);
		return new ServiceHost(app, time);
	}

	public async ValueTask DisposeAsync() {
		Client.Dispose();
		await app.DisposeAsync();
	}
}

static class HttpExtensions {
	public static CancellationToken Cancel => TestContext.Current.CancellationToken;

	public static async Task<JsonElement> JsonAsync(this HttpResponseMessage response) {
		var text = await response.Content.ReadAsStringAsync(Cancel);
		return JsonDocument.Parse(text).RootElement;
	}

	public static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

	public static StringContent Xml(string xml) => new(xml, Encoding.UTF8, "application/xml");

	public static AuthenticationHeaderValue Basic(string username, string password)
		=> new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{password}")));

	public static async Task<HttpResponseMessage> SendAsync(this HttpClient client, HttpMethod method, string url,
		HttpContent? content = null, AuthenticationHeaderValue? authorization = null, string? simulateFailure = null) {
		using var request = new HttpRequestMessage(method, url) { Content = content };
		request.Headers.Authorization = authorization;
		if (simulateFailure is not null) request.Headers.Add("X-Simulate-Failure", simulateFailure);
		return await client.SendAsync(request, Cancel);
	}
}
