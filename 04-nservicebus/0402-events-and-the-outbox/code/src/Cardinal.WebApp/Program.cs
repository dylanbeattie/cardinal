using System.Diagnostics;
using Cardinal.Messages;
using Cardinal.Plumbing;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Handlers;
using Cardinal.WebApp.Hubs;
using Cardinal.WebApp.Messaging;
using Cardinal.WebApp.Purchases;
using Cardinal.WebApp.Quotes;
using Cardinal.WebApp.Telemetry;
using Microsoft.AspNetCore.Mvc;
using Npgsql;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);
builder.AddTelemetry()
	.WithTracing(tracing => tracing
		.AddSource("Npgsql")
		.AddAspNetCoreInstrumentation())
	.WithMetrics(metrics => metrics
		.AddMeter("Npgsql")
		.AddAspNetCoreInstrumentation());
builder.Services.AddSingleton<BusinessMetrics>();
builder.Services.AddControllersWithViews(
	options => options.Filters.Add<AutoValidateAntiforgeryTokenAttribute>()
);
builder.Services.AddRouting(options => options.LowercaseUrls = true);
builder.Services.AddHttpClient();
builder.Services.AddSignalR();
builder.Services.AddMessaging();
builder.Services.AddSingleton<NServiceBusBridge>();
builder.Services.AddScoped<IInbox, Inbox>();
builder.Services.AddScoped<IMessageBus, OutboxMessageBus>();
builder.Services.AddHostedService<OutboxDispatcher>();
builder.Services.AddQuoteMessageHandlers();
builder.Services.AddMessageHandler<QuotesChanged, QuotesChangedHandler>();
builder.Services.AddScoped<QuoteAggregator>();
builder.Services.AddHostedService<QuoteDeadlineWorker>();
builder.Services.AddPurchaseMessageHandlers();
builder.Services.AddScoped<PaymentChecker>();
builder.Services.AddHostedService<PaymentCheckWorker>();

var connectionString = builder.Configuration.GetConnectionString("cardinal");
var database = new NpgsqlDataSourceBuilder(connectionString)
	// Some queries run all day, even when there aren't any customers. Don't trace those.
	.ConfigureTracing(
		tracing => tracing.ConfigureCommandFilter(_ => Activity.Current is not null)
	)
	.Build();
builder.Services.AddDatabase(database);
builder.AddEndpoint("Cardinal.WebApp", (endpoint, routing) => {
	endpoint.UseDatabase(database);
	routing.RouteToEndpoint(typeof(LookupVehicle), "Cardinal.VehicleService");
	routing.RouteToEndpoint(typeof(SendEmail), "Cardinal.EmailService");
});
#if DEBUG
if (builder.Environment.IsDevelopment()) builder.Services.AddSassCompiler();
#endif

var app = builder.Build();

using (var scope = app.Services.CreateScope()) {
	scope.ServiceProvider.GetRequiredService<CardinalDbContext>().Database.EnsureCreated();
}

if (!app.Environment.IsDevelopment()) app.UseHsts();

app.UseExceptionHandler("/Home/Error");
app.UseStatusCodePagesWithReExecute("/Home/Error", "?statusCode={0}");
app.UseHttpsRedirection();
app.MapStaticAssets();
app.MapHub<QuotesHub>("/hubs/quotes");
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}").WithStaticAssets();

app.Run();