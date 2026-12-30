namespace Cardinal.Simulators.Bullfrog;

/// <summary>A proposal, as Bullfrog's underwriters see it: Bullfrog's codes, and the value in whole pounds.</summary>
public sealed record BullfrogRisk {
	public required DateOnly DateOfBirth { get; init; }
	public required string LicenceCode { get; init; }
	public required int LicenceYears { get; init; }
	public required int Ncd { get; init; }
	public required string RegNo { get; init; }
	public required int Year { get; init; }
	public required int Cc { get; init; }
	public required string FuelCode { get; init; }
	public required int ValuePounds { get; init; }
	public required string CoverCode { get; init; }
	public required DateOnly StartDate { get; init; }

	public int AgeAtStart {
		get {
			var age = StartDate.Year - DateOfBirth.Year;
			return DateOfBirth.AddYears(age) > StartDate ? age - 1 : age;
		}
	}
}
