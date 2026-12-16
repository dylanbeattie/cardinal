using Cardinal.VehicleValuationService;

var builder = WebApplication.CreateSlimBuilder(args);
builder.AddVehicleValuation();

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapVehicleValuation();

app.Run();
