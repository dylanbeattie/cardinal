using Cardinal.Messages;
using Cardinal.PaymentGateway;
using Cardinal.Plumbing;

var builder = Host.CreateApplicationBuilder(args);
builder.AddTelemetry();
builder.Services.AddHttpClient();
builder.Services.AddSingleton<Retry>();
builder.Services.AddSingleton<PaymentClient>();
builder.Services.AddMessaging();
builder.Services.AddMessageHandler<CheckPayment, CheckPaymentHandler>();
builder.Services.AddMessageHandler<RefundPayment, RefundPaymentHandler>();

builder.Build().Run();