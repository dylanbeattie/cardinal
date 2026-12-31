using Cardinal.Messages;
using Cardinal.Plumbing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Cardinal.Insurers.Common;

public static class InsurerExtensions {
	extension(IHostApplicationBuilder builder) {
		/// <summary>Sets up everything that a service needs to talk to one insurer.</summary>
		public void AddInsurer<T>() where T : class, IInsurer {
			builder.AddTelemetry();
			builder.Services.AddHttpClient();
			builder.Services.AddSingleton<IInsurer, T>();
			builder.Services.AddSingleton<Retry>();
			builder.Services.AddSingleton(TimeProvider.System);
			builder.Services.AddSingleton<CircuitBreaker>();
			builder.Services.AddMessaging();
			builder.Services.AddMessageHandler<QuoteRequested, QuoteRequestedHandler>();
			builder.Services.AddMessageHandler<PolicyPaidFor, PolicyPaidForHandler>();
		}
	}
}