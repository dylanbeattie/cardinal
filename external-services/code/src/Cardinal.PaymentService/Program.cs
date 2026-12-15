using Cardinal.PaymentService;

var builder = WebApplication.CreateBuilder(args);
builder.AddPayments();

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapPayments();

app.Run();
