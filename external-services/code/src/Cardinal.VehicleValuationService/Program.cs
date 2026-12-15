using Cardinal.VehicleValuationService;

var builder = WebApplication.CreateBuilder(args);
builder.AddVehicleValuation();

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapVehicleValuation();

app.Run();
