namespace Cardinal.VehicleValuationService;

/// <summary>
/// A vehicle to value. Make, model, year, fuel and engine size are the same as the Vehicle Information
/// Service returns. Mileage is optional: without it, the valuation assumes an average mileage.
/// </summary>
public sealed record ValuationRequest(
	string? Registration,
	string? Make,
	string? Model,
	int? YearOfManufacture,
	string? FuelType,
	int? EngineSize,
	int? Mileage
);

public sealed record Valuation {
	public string? Registration { get; init; }
	public required string Make { get; init; }
	public required string Model { get; init; }
	public required int YearOfManufacture { get; init; }
	public required int Mileage { get; init; }

	/// <summary>True when the request had no mileage, and the valuation assumed an average one.</summary>
	public required bool MileageEstimated { get; init; }

	public required string Currency { get; init; }

	/// <summary>The most likely private sale price, in whole pounds.</summary>
	public required int EstimatedValue { get; init; }

	public required int LowValue { get; init; }
	public required int HighValue { get; init; }
	public required DateOnly ValuationDate { get; init; }
}
