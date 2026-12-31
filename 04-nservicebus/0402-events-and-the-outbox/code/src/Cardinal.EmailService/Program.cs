using Cardinal.Plumbing;

var builder = Host.CreateApplicationBuilder(args);
builder.AddTelemetry();
builder.AddEndpoint("Cardinal.EmailService");

builder.Build().Run();