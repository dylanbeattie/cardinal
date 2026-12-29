using Cardinal.Plumbing;
using Cardinal.VehicleService;

var builder = Host.CreateApplicationBuilder(args);
builder.AddTelemetry();
builder.Services.AddHttpClient();
builder.Services.AddSingleton(
	builder.Configuration.GetRequiredSection(VehicleInformationSettings.SECTION_NAME)
		.Get<VehicleInformationSettings>()!
);
builder.Services.ConfigureHttpClientDefaults(http => http.ConfigureHttpClient(
	client => client.Timeout = TimeSpan.FromSeconds(4)
));
builder.AddEndpoint("Cardinal.VehicleService");

builder.Build().Run();
