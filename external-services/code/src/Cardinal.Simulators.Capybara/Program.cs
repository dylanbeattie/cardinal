using Cardinal.Simulators.Capybara;

var builder = WebApplication.CreateSlimBuilder(args);
builder.AddCapybara();

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapCapybara();

app.Run();
