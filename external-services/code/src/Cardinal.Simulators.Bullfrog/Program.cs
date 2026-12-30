using Cardinal.Simulators.Bullfrog;

var builder = WebApplication.CreateSlimBuilder(args);
builder.AddBullfrog();

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapBullfrog();

app.Run();
