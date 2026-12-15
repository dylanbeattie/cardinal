using Cardinal.Insurers.Bullfrog;

var builder = WebApplication.CreateBuilder(args);
builder.AddBullfrog();

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapBullfrog();

app.Run();
