namespace Cardinal.VehicleInformationService;

/// <summary>
/// A vehicle, in the same shape as the DVSA MOT history data, plus body type and transmission, which
/// the DVSA data doesn't have. Dates and numbers are strings where the DVSA format has strings.
/// </summary>
public sealed record Vehicle {
	public required string Registration { get; init; }
	public required string? FirstUsedDate { get; init; }
	public required string RegistrationDate { get; init; }
	public required string ManufactureDate { get; init; }
	public required string PrimaryColour { get; init; }
	public required string SecondaryColour { get; init; }
	public required string? EngineSize { get; init; }
	public required string Model { get; init; }
	public required string Make { get; init; }
	public required string FuelType { get; init; }

	/// <summary>Not in the DVSA data: made up from simple rules about the make and model.</summary>
	public required string BodyType { get; init; }

	/// <summary>Not in the DVSA data: made up from simple rules about the fuel, year and make.</summary>
	public required string Transmission { get; init; }

	public required string? LastMotTestDate { get; init; }
	public required List<MotTest> MotTests { get; init; }
}

public sealed record MotTest {
	public required string CompletedDate { get; init; }
	public required long MotTestNumber { get; init; }
	public required string DataSource { get; init; }
	public required string? ExpiryDate { get; init; }
	public required string RegMarkTimeOfTest { get; init; }
	public required string TestResult { get; init; }
	public required string? OdometerValue { get; init; }
	public required string? OdometerUnit { get; init; }
	public required string OdometerResultType { get; init; }
	public required List<MotDefect> Defects { get; init; }
}

public sealed record MotDefect(bool Dangerous, string Text, string Type);
