namespace Cardinal.VehicleService;

/// <summary>The parts we need of the Vehicle Information Service's reply.</summary>
public record VehicleReply(
	string Registration,
	string Make,
	string Model,
	string PrimaryColour,
	string FuelType,
	int? EngineSize,
	DateOnly ManufactureDate,
	string BodyType,
	string Transmission
);
