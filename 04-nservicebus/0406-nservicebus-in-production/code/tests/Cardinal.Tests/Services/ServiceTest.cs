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

	protected ServiceTest(params (string Key, string Value)[] settings) {
		var configuration = new ConfigurationBuilder().AddInMemoryCollection(
			settings.Select(setting => KeyValuePair.Create(setting.Key, (string?) setting.Value))
		).Build();
		services = new ServiceCollection()
			.AddLogging()
			.AddHttpClient()
			.ConfigureHttpClientDefaults(
				http => http.AddHttpMessageHandler(External.Http.CreateHttpMessageHandler)
			)
			.AddSingleton<IConfiguration>(configuration)
			.AddSingleton(_ => configuration
				.GetRequiredSection(VehicleInformationSettings.SECTION_NAME)
				.Get<VehicleInformationSettings>()!)
			.BuildServiceProvider();
	}

	/// <summary>
	/// Gives a message to a handler, and returns the one message it sends in reply.
	/// </summary>
	internal async Task<object> Handle<THandler, TMessage>(
		TMessage message,
		params object[] dependencies
	) where THandler : IHandleMessages<TMessage> {
		var context = new TestableMessageHandlerContext {
			CancellationToken = TestContext.Current.CancellationToken
		};
		await ActivatorUtilities.CreateInstance<THandler>(services, dependencies)
			.Handle(message, context);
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