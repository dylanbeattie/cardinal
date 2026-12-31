using Cardinal.Plumbing;
using Cardinal.VehicleService;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NServiceBus.Testing;

namespace Cardinal.Tests.Services;

/// <summary>
/// Runs a service's message handler, with fake external services.
/// </summary>
public abstract class ServiceTest : IAsyncDisposable {
	private readonly ServiceProvider services;

	internal FakeExternalServices External { get; } = new();
	internal FakeMessageBus Bus { get; } = new();

	/// <summary>Pretends that NServiceBus has tried this message before, and it failed.</summary>
	protected bool IsLastTry { get; set; }

	protected ServiceTest(params (string Key, string Value)[] settings) {
		var configuration = new ConfigurationBuilder().AddInMemoryCollection([
			new("Retry:TimeoutSeconds", "1"),
			new("Retry:WaitSeconds", "0.01")
		]).AddInMemoryCollection(
			settings.Select(setting => KeyValuePair.Create(setting.Key, (string?) setting.Value))
		).Build();
		services = new ServiceCollection()
			.AddLogging()
			.AddMetrics()
			.AddHttpClient()
			.ConfigureHttpClientDefaults(
				http => http.AddHttpMessageHandler(External.Http.CreateHttpMessageHandler)
			)
			.AddSingleton<IConfiguration>(configuration)
			.AddSingleton(_ => configuration
				.GetRequiredSection(VehicleInformationSettings.SECTION_NAME)
				.Get<VehicleInformationSettings>()!)
			.AddSingleton<IMessageBus>(Bus)
			.AddSingleton<PlumbingMetrics>()
			.AddSingleton<Retry>()
			.AddSingleton(TimeProvider.System)
			.AddSingleton<CircuitBreaker>()
			.BuildServiceProvider();
	}

	/// <summary>
	/// Gives a message to a handler, and returns the one message it sends in reply. The handler can be
	/// one of our own, or NServiceBus's.
	/// </summary>
	internal async Task<object> Handle<THandler, TMessage>(
		TMessage message,
		params object[] dependencies
	) where THandler : notnull {
		var cancel = TestContext.Current.CancellationToken;
		var handler = ActivatorUtilities.CreateInstance<THandler>(services, dependencies);
		if (handler is IMessageHandler<TMessage> ours) {
			await ours.HandleAsync(message, cancel);
			return Bus.Messages.ShouldHaveSingleItem();
		}

		var context = new TestableMessageHandlerContext {
			CancellationToken = cancel
		};
		if (IsLastTry) context.MessageHeaders[Headers.DelayedRetries] = $"{RetryExtensions.RETRIES}";
		await ((IHandleMessages<TMessage>) handler).Handle(message, context);
		Bus.KeepAll(context);
		return Bus.Messages.ShouldHaveSingleItem();
	}

	protected T Create<T>(params object[] dependencies)
		=> ActivatorUtilities.CreateInstance<T>(services, dependencies);

	public ValueTask DisposeAsync() {
		GC.SuppressFinalize(this);
		return services.DisposeAsync();
	}
}