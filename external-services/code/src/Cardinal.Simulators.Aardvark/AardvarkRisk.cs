namespace Cardinal.Simulators.Aardvark;

/// <summary>What Aardvark rates: a driver, a car and a cover type, in Aardvark's own codes.</summary>
public sealed record AardvarkRisk {
	public required DateOnly DateOfBirth { get; init; }
	public required string LicenceType { get; init; }
	public required int LicenceHeldYears { get; init; }
	public required int NoClaimsBonusYears { get; init; }
	public required string Registration { get; init; }
	public required int YearOfManufacture { get; init; }
	public required decimal EngineSizeLitres { get; init; }
	public required string FuelType { get; init; }
	public required decimal Value { get; init; }
	public required string CoverType { get; init; }
	public required DateOnly StartDate { get; init; }

	/// <summary>The driver's age when the cover starts.</summary>
	public int DriverAge {
		get {
			var age = StartDate.Year - DateOfBirth.Year;
			return DateOfBirth.AddYears(age) > StartDate ? age - 1 : age;
		}
	}
}
