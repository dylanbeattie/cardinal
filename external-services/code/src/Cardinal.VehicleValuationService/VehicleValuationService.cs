using Cardinal.FailureSimulator;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Cardinal.VehicleValuationService;

/// <summary>Vehicle valuations: the estimated market value of a used car.</summary>
public static class VehicleValuationService {
	public static WebApplicationBuilder AddVehicleValuation(this WebApplicationBuilder builder) {
		builder.Services.AddOpenApi();
		builder.Services.AddProblemDetails();
		builder.Services.AddFailureSimulation(builder.Configuration);
		builder.Services.TryAddSingleton(TimeProvider.System);
		builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.TypeInfoResolverChain.Insert(0, ValuationJsonContext.Default));
		return builder;
	}

	public static WebApplication MapVehicleValuation(this WebApplication app) {
		app.UseFailureSimulation();
		app.MapOpenApi();
		app.MapPost("/v1/valuations", Value)
			.WithName("ValueVehicle")
			.WithFailureSimulation();
		app.MapFailureSimulationDashboard();
		return app;
	}

	private static IResult Value(ValuationRequest request, TimeProvider time) {
		var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
		var errors = new Dictionary<string, string[]>();
		if (String.IsNullOrWhiteSpace(request.Make)) errors["make"] = ["Required."];
		if (String.IsNullOrWhiteSpace(request.Model)) errors["model"] = ["Required."];
		if (request.YearOfManufacture is null) errors["yearOfManufacture"] = ["Required."];
		else if (request.YearOfManufacture < 1900 || request.YearOfManufacture > today.Year + 1) errors["yearOfManufacture"] = [$"Must be from 1900 to {today.Year + 1}."];
		if (request.EngineSize is < 0 or > 10_000) errors["engineSize"] = ["Must be from 0 to 10000 (cc)."];
		if (request.Mileage is < 0 or > 1_000_000) errors["mileage"] = ["Must be from 0 to 1000000."];
		if (errors.Count > 0) return Results.ValidationProblem(errors);

		var year = request.YearOfManufacture!.Value;
		var mileage = request.Mileage ?? Math.Max(0, today.Year - year) * Valuer.AVERAGE_ANNUAL_MILEAGE;
		var (estimate, low, high) = Valuer.Value(request.Make!, request.Model!, year, request.FuelType, request.EngineSize, mileage, today);

		return Results.Ok(new Valuation {
			Registration = request.Registration?.Replace(" ", "").ToUpperInvariant(),
			Make = request.Make!.Trim(),
			Model = request.Model!.Trim(),
			YearOfManufacture = year,
			Mileage = mileage,
			MileageEstimated = request.Mileage is null,
			Currency = "GBP",
			EstimatedValue = estimate,
			LowValue = low,
			HighValue = high,
			ValuationDate = today
		});
	}
}
