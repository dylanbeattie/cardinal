using Cardinal.Messages;
using Cardinal.Plumbing;
using Cardinal.ValuationService;

var builder = Host.CreateApplicationBuilder(args);
builder.AddTelemetry();
builder.Services.AddHttpClient();
builder.Services.AddSingleton<Retry>();
builder.Services.AddMessaging();
builder.Services.AddMessageHandler<VehicleFound, VehicleFoundHandler>();

builder.Build().Run();
