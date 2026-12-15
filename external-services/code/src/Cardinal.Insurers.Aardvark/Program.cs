using Cardinal.Insurers.Aardvark;

var builder = WebApplication.CreateBuilder(args);
builder.AddAardvark();

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapAardvark();

app.Run();
