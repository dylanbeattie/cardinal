using Cardinal.PaymentGateway;
using Cardinal.Plumbing;

var builder = Host.CreateApplicationBuilder(args);
builder.AddTelemetry();
builder.Services.AddHttpClient();
builder.Services.ConfigureHttpClientDefaults(http => http.ConfigureHttpClient(
	client => client.Timeout = TimeSpan.FromSeconds(5)
));
builder.Services.AddSingleton<PaymentClient>();
builder.AddEndpoint("Cardinal.PaymentGateway");

builder.Build().Run();