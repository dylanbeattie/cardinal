namespace Cardinal.Simulators.Capybara;

/// <summary>A quotation request once Capybara has checked it: money in minor units, the licence in months.</summary>
public sealed record CapybaraRisk {
	public required DateOnly BirthDate { get; init; }
	public required string LicenceKind { get; init; }
	public required int LicenceHeldMonths { get; init; }
	public required int NoClaimsYears { get; init; }
	public required string RegistrationMark { get; init; }
	public required int YearOfManufacture { get; init; }
	public required int EngineCapacityCc { get; init; }
	public required string Fuel { get; init; }
	public required long ValueMinor { get; init; }
	public required int CoverLevel { get; init; }
	public required DateOnly StartsOn { get; init; }

	public int AgeOnStart {
		get {
			var age = StartsOn.Year - BirthDate.Year;
			return BirthDate.AddYears(age) > StartsOn ? age - 1 : age;
		}
	}

	public int VehicleAgeOnStart => StartsOn.Year - YearOfManufacture;
}
