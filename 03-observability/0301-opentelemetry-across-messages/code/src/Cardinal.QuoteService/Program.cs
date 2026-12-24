using Cardinal.Messages;
using Cardinal.Plumbing;
using Cardinal.QuoteService;
using Cardinal.QuoteService.Insurers;

var builder = Host.CreateApplicationBuilder(args);
builder.AddTelemetry();
builder.Services.AddHttpClient();
builder.Services.AddSingleton<Retry>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<CircuitBreaker>();
builder.Services.AddMessaging();
builder.Services.AddMessageHandler<QuoteRequested, QuoteRequestedHandler>();
builder.Services.AddMessageHandler<PolicyPaidFor, PolicyPaidForHandler>();

// Each copy of this service talks to one insurer. Cardinal.AppHost says which.
var insurer = builder.Configuration["Insurer"];
_ = insurer switch {
	"Aardvark" => builder.Services.AddSingleton<IInsurer, Aardvark>(),
	"Bullfrog" => builder.Services.AddSingleton<IInsurer, Bullfrog>(),
	"Capybara" => builder.Services.AddSingleton<IInsurer, Capybara>(),
	_ => throw new InvalidOperationException(
		$"Unknown insurer: '{insurer}'. Run Cardinal.AppHost, which sets one."
	)
};

builder.Build().Run();