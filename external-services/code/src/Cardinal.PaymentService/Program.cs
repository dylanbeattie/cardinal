using Cardinal.PaymentService;

var builder = WebApplication.CreateSlimBuilder(args);
builder.AddPayments();

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapPayments();

app.Run();
