using Cardinal.FailureSimulator;
using Cardinal.VehicleInformationService;
using Cardinal.VehicleInformationService.Generation;
using Cardinal.VehicleInformationService.Registrations;

var builder = WebApplication.CreateSlimBuilder(args);
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddFailureSimulation(builder.Configuration);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(_ => VehicleWeights.LoadEmbedded());
builder.Services.AddSingleton<VehicleGenerator>();
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.TypeInfoResolverChain.Insert(0, VehicleJsonContext.Default));

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseFailureSimulation();
app.MapOpenApi();

// The same path as the DVSA MOT history API.
app.MapGet("/v1/trade/vehicles/registration/{registration}", (string registration, VehicleGenerator generator, TimeProvider time) => {
	var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
	if (!RegistrationNumber.TryParse(registration, today, out var plate, out var problem)) {
		return problem.IsValidFormat
			? Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Vehicle not found", detail: problem.Detail)
			: Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Invalid registration number", detail: problem.Detail);
	}
	return Results.Ok(generator.Generate(plate, today));
})
	.WithName("GetVehicleByRegistration")
	.WithFailureSimulation();

app.MapFailureSimulationDashboard();

app.Run();

// For WebApplicationFactory in the tests.
public partial class Program;
