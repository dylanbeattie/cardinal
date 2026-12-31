using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Cardinal.Plumbing;

public static class TelemetryExtensions {
	extension(IHostApplicationBuilder builder) {
		/// <summary>
		/// Collects traces, metrics and logs, and sends them wherever OTEL_EXPORTER_OTLP_ENDPOINT says.
		/// </summary>
		public OpenTelemetryBuilder AddTelemetry() {
			var telemetry = builder.AddOpenTelemetry()
				.WithTracing(tracing => tracing
					.AddSource("Cardinal.*", "NServiceBus.*")
					.AddHttpClientInstrumentation())
				.WithMetrics(metrics => metrics
					.AddMeter("Cardinal.*", "NServiceBus.*")
					.AddHttpClientInstrumentation())
				.WithLogging(
					configureBuilder: null,
					configureOptions: options => options.IncludeFormattedMessage = true
				);
			// Aspire sets this. In the tests, nobody does, so there's nowhere to send anything.
			if (builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"] is not null) {
				telemetry.UseOtlpExporter();
			}
			return telemetry;
		}
	}
}