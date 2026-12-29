using Cardinal.Messages;
using Cardinal.Plumbing;
using Cardinal.VehicleService;

var builder = Host.CreateApplicationBuilder(args);
builder.AddTelemetry();
builder.Services.AddHttpClient();
builder.Services.AddSingleton(
	builder.Configuration.GetRequiredSection(VehicleInformationSettings.SECTION_NAME)
		.Get<VehicleInformationSettings>()!
);
builder.Services.AddSingleton<Retry>();
builder.Services.AddMessaging();
builder.Services.AddMessageHandler<LookUpVehicle, LookUpVehicleHandler>();

builder.Build().Run();
