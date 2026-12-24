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
using Microsoft.EntityFrameworkCore;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);
builder.AddTelemetry()
	.WithTracing(tracing => tracing.AddAspNetCoreInstrumentation())
	.WithMetrics(metrics => metrics.AddAspNetCoreInstrumentation());
builder.Services.AddSingleton<BusinessMetrics>();
builder.Services.AddControllersWithViews(
	options => options.Filters.Add<AutoValidateAntiforgeryTokenAttribute>()
);
builder.Services.AddRouting(options => options.LowercaseUrls = true);
builder.Services.AddHttpClient();
builder.Services.AddSignalR();
builder.Services.AddMessaging();
builder.Services.AddScoped<IInbox, Inbox>();
builder.Services.AddScoped<IMessageBus, OutboxMessageBus>();
builder.Services.AddHostedService<OutboxDispatcher>();
builder.Services.AddMessageHandler<VehicleFound, VehicleHandler>();
builder.Services.AddMessageHandler<VehicleNotRecognised, VehicleHandler>();
builder.Services.AddMessageHandler<VehicleLookupFailed, VehicleHandler>();
builder.Services.AddMessageHandler<VehicleValued, ValuationHandler>();
builder.Services.AddMessageHandler<VehicleValuationFailed, ValuationHandler>();
builder.Services.AddMessageHandler<QuoteReceived, QuoteHandler>();
builder.Services.AddMessageHandler<QuoteDeclined, QuoteHandler>();
builder.Services.AddMessageHandler<QuoteFailed, QuoteHandler>();
builder.Services.AddMessageHandler<QuotesChanged, QuotesChangedHandler>();
builder.Services.AddScoped<QuoteAggregator>();
builder.Services.AddHostedService<QuoteDeadlineWorker>();
builder.Services.AddMessageHandler<PaymentConfirmed, PurchaseSaga>();
builder.Services.AddMessageHandler<PaymentNotMade, PurchaseSaga>();
builder.Services.AddMessageHandler<PolicyActivated, PurchaseSaga>();
builder.Services.AddMessageHandler<PolicyActivationFailed, PurchaseSaga>();
builder.Services.AddMessageHandler<PaymentRefunded, PurchaseSaga>();
builder.Services.AddScoped<PaymentChecker>();
builder.Services.AddHostedService<PaymentCheckWorker>();
builder.Services.AddDbContext<CardinalDbContext>((services, options)
	=> options.UseNpgsql(
		services.GetRequiredService<IConfiguration>().GetConnectionString("cardinal")
	));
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