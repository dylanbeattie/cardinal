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

builder.AddDotnetProject(
	"webapp",
	"../Cardinal.WebApp",
	options => options.LaunchProfileName = "http"
)
	.WithReference(rabbitmq)
	.WithReference(cardinal)
	.WaitFor(rabbitmq)
	.WaitFor(cardinal);

builder.AddDotnetProject("vehicle-service", "../Cardinal.VehicleService")
	.WithReplicas(3)
	.WithReference(rabbitmq)
	.WaitFor(rabbitmq);

builder.AddDotnetProject("valuation-service", "../Cardinal.ValuationService")
	.WithReference(rabbitmq)
	.WaitFor(rabbitmq);

builder.AddDotnetProject("email-service", "../Cardinal.EmailService")
	.WithReference(rabbitmq)
	.WaitFor(rabbitmq);

builder.AddDotnetProject("payment-gateway", "../Cardinal.PaymentGateway")
	.WithReference(rabbitmq)
	.WaitFor(rabbitmq);

AddInsurer("Aardvark");
AddInsurer("Bullfrog");
AddInsurer("Capybara");

builder.Build().Run();

void AddExternalService(string name, int port) {
	var dashboard = $"http://localhost:{port}/failures";
	builder.AddContainer(name, $"cardinal-{name}")
		.WithHttpEndpoint(port: port, targetPort: 8080)
		.WithUrl(dashboard, "Failure dashboard");
}


// Each insurer has a program of its own, so each has a queue of its own.
void AddInsurer(string name) {
	builder.AddDotnetProject($"{name.ToLowerInvariant()}-quotes", $"../Cardinal.Insurers.{name}")
		.WithReference(rabbitmq)
		.WaitFor(rabbitmq);
}