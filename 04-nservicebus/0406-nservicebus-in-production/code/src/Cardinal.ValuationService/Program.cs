using Cardinal.Plumbing;

var builder = Host.CreateApplicationBuilder(args);
builder.AddTelemetry();
builder.Services.AddHttpClient();
builder.Services.ConfigureHttpClientDefaults(http => http.ConfigureHttpClient(
	client => client.Timeout = TimeSpan.FromSeconds(4)
));
builder.AddEndpoint("Cardinal.ValuationService");

builder.Build().Run();
