using Cardinal.Insurers.Capybara;

var builder = WebApplication.CreateSlimBuilder(args);
builder.AddCapybara();

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapCapybara();

app.Run();
