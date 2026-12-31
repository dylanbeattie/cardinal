using Cardinal.Plumbing;

var builder = Host.CreateApplicationBuilder(args);
builder.AddTelemetry();
// If the mail server's down, slow down until it's back, instead of giving up on every email.
builder.AddEndpoint("Cardinal.EmailService", (endpoint, _) => endpoint.Recoverability()
	.OnConsecutiveFailures(5, new RateLimitSettings(TimeSpan.FromSeconds(5)))
);

builder.Build().Run();