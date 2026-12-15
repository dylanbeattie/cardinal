using System.Globalization;
using Cardinal.FailureSimulator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace Cardinal.ExternalServices.Tests;

/// <summary>
/// A tiny service running in memory, with one endpoint that can fail (/fail), one that can't
/// (/safe), and the dashboard.
/// </summary>
sealed class TestService : IAsyncDisposable {
	public const string BODY = """{"message":"Hello from a simulated service"}""";

	private readonly WebApplication app;

	public HttpClient Client { get; }
	public FakeTimeProvider Time { get; }

	private TestService(WebApplication app) {
		this.app = app;
		Client = app.GetTestClient();
		Time = (FakeTimeProvider) app.Services.GetRequiredService<TimeProvider>();
	}

	public static async Task<TestService> StartAsync(FailureSettings? settings = null, IGenerateRandomNumbers? dice = null, IFailureResponses? responses = null) {
		var builder = WebApplication.CreateSlimBuilder();
		builder.WebHost.UseTestServer();
		builder.Logging.ClearProviders();
		// Like an AOT service, the host has no JSON metadata for the library's types: the library
		// must bring its own.
		builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.TypeInfoResolverChain.Clear());
		builder.Configuration.AddInMemoryCollection(ToConfiguration(settings ?? new()));
		if (dice is not null) builder.Services.AddSingleton(dice);
		builder.Services.AddSingleton<TimeProvider>(new FakeTimeProvider());
		builder.Services.AddFailureSimulation(builder.Configuration);
		if (responses is not null) builder.Services.AddSingleton(responses);

		var app = builder.Build();
		app.UseFailureSimulation();
		app.MapGet("/fail", () => Results.Text(BODY, "application/json")).WithFailureSimulation();
		app.MapGet("/safe", () => Results.Text(BODY, "application/json"));
		app.MapFailureSimulationDashboard();
		await app.StartAsync(TestContext.Current.CancellationToken);

		return new TestService(app);
	}

	public static Dictionary<string, string?> ToConfiguration(FailureSettings settings)
		=> typeof(FailureSettings).GetProperties()
			.Where(property => property.CanWrite)
			.ToDictionary(
				property => $"{FailureSettings.SECTION_NAME}:{property.Name}",
				property => Convert.ToString(property.GetValue(settings), CultureInfo.InvariantCulture)
			);

	public async ValueTask DisposeAsync() {
		Client.Dispose();
		await app.DisposeAsync();
	}
}

/// <summary>Dice that roll whatever the test tells them to.</summary>
sealed class ScriptedDice(params int[] percentiles) : IGenerateRandomNumbers {
	private readonly Queue<int> rolls = new(percentiles);

	/// <summary>What Between returns; by default, the maximum.</summary>
	public Func<int, int, int> Between { get; init; } = (_, max) => max;

	public int Percentile() => rolls.Count > 0 ? rolls.Dequeue() : 99;
	int IGenerateRandomNumbers.Between(int min, int max) => Between(min, max);
}
