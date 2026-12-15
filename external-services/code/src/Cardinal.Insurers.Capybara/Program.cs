using Cardinal.Insurers.Capybara;

var builder = WebApplication.CreateBuilder(args);
builder.AddCapybara();

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapCapybara();

app.Run();
