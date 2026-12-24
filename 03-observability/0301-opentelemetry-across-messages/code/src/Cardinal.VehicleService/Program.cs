using Cardinal.Messages;
using Cardinal.Plumbing;
using Cardinal.VehicleService;

var builder = Host.CreateApplicationBuilder(args);
builder.AddTelemetry();
builder.Services.AddHttpClient();
builder.Services.AddSingleton<Retry>();
builder.Services.AddMessaging();
builder.Services.AddMessageHandler<LookUpVehicle, LookUpVehicleHandler>();

builder.Build().Run();
