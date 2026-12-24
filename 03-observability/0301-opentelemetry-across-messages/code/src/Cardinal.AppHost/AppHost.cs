using Aspire.Hosting.Dotnet;
using Microsoft.Extensions.Configuration;

var builder = DistributedApplication.CreateBuilder(args);

// The simulated external services. Build their images first, with "docker compose build" in
// external-services/code.
AddExternalService("vehicle-information", 5236);
AddExternalService("vehicle-valuation", 5237);
AddExternalService("aardvark", 5238);
AddExternalService("bullfrog", 5239);
AddExternalService("capybara", 5240);
AddExternalService("payments", 5241);

builder.AddContainer("mailpit", "axllent/mailpit", "v1.35.1")
	.WithHttpEndpoint(port: 8025, targetPort: 8025)
	.WithEndpoint(port: 1025, targetPort: 1025, name: "smtp");

var rabbitmq = builder.AddRabbitMQ("rabbitmq").WithManagementPlugin();
var cardinal = builder.AddPostgres("postgres").AddDatabase("cardinal");

var grafana = builder.Configuration.GetValue("Grafana", false) ? AddGrafana() : null;

AddService("webapp", "../Cardinal.WebApp", launchProfile: "http")
	.WithReference(cardinal)
	.WaitFor(cardinal);
AddService("vehicle-service", "../Cardinal.VehicleService").WithReplicas(3);
AddService("valuation-service", "../Cardinal.ValuationService");
AddService("email-service", "../Cardinal.EmailService");
AddService("payment-gateway", "../Cardinal.PaymentGateway");
AddQuoteService("Aardvark");
AddQuoteService("Bullfrog");
AddQuoteService("Capybara");

builder.Build().Run();

void AddExternalService(string name, int port) {
	var dashboard = $"http://localhost:{port}/failures";
	builder.AddContainer(name, $"cardinal-{name}")
		.WithHttpEndpoint(port: port, targetPort: 8080)
		.WithUrl(dashboard, "Failure dashboard");
}

IResourceBuilder<DotnetProjectResource> AddService(
	string name,
	string path,
	string? launchProfile = null
) {
	var service = builder
		.AddDotnetProject(name, path, options => options.LaunchProfileName = launchProfile)
		.WithReference(rabbitmq)
		.WaitFor(rabbitmq);
	// Aspire has already set this, to send everything to its own dashboard.
	if (grafana is not null) service.WithEnvironment(
		"OTEL_EXPORTER_OTLP_ENDPOINT",
		grafana.GetEndpoint("otlp")
	);
	return service;
}

// The same program each time, with a different insurer. Its name decides the name of its queue, so
// each gets its own.
void AddQuoteService(string insurer)
	=> AddService($"{insurer.ToLowerInvariant()}-quotes", "../Cardinal.QuoteService")
		.WithEnvironment("Insurer", insurer)
		.WithEnvironment("DOTNET_APPLICATIONNAME", $"Cardinal.QuoteService.{insurer}");

// Grafana, with somewhere to keep traces, metrics and logs, in one container. It's for development.
// In production, each of those is a service of its own.
IResourceBuilder<ContainerResource> AddGrafana()
	=> builder.AddContainer("grafana", "grafana/otel-lgtm", "0.44.0")
		.WithHttpEndpoint(port: 3000, targetPort: 3000)
		.WithHttpEndpoint(targetPort: 4317, name: "otlp")
		.WithBindMount("grafana/cardinal.json", "/cardinal.json", isReadOnly: true)
		.WithEnvironment("GF_DASHBOARDS_DEFAULT_HOME_DASHBOARD_PATH", "/cardinal.json");