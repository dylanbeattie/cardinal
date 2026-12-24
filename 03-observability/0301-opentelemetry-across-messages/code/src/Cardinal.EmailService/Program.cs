using Cardinal.EmailService;
using Cardinal.Messages;
using Cardinal.Plumbing;

var builder = Host.CreateApplicationBuilder(args);
builder.AddTelemetry();
builder.Services.AddMessaging();
builder.Services.AddMessageHandler<SendEmail, SendEmailHandler>();

builder.Build().Run();