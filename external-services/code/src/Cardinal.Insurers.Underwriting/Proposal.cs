namespace Cardinal.Insurers.Underwriting;

/// <summary>
/// Everything an underwriter needs to price a policy. Each insurer has its own request format: it
/// turns that into a proposal, so they can all share one way of pricing it.
/// </summary>
public sealed record Proposal {
	public required string Title { get; init; }
	public required string FirstName { get; init; }
	public required string LastName { get; init; }
	public required DateOnly DateOfBirth { get; init; }
	public required LicenceType LicenceType { get; init; }
	public required int LicenceYears { get; init; }
	public required int NoClaimsYears { get; init; }
	public required string Registration { get; init; }
	public required string Make { get; init; }
	public required string Model { get; init; }
	public required int Year { get; init; }
	public required int EngineCc { get; init; }
	public required Fuel Fuel { get; init; }
	public required decimal VehicleValue { get; init; }
	public required CoverType Cover { get; init; }
	public required DateOnly StartDate { get; init; }

	/// <summary>The driver's age when the policy starts.</summary>
	public int DriverAge {
		get {
			var age = StartDate.Year - DateOfBirth.Year;
			return DateOfBirth.AddYears(age) > StartDate ? age - 1 : age;
		}
	}

	public int VehicleAge => StartDate.Year - Year;
}

public enum LicenceType { FullUk, FullUkAutomatic, ProvisionalUk, FullEu, FullEuropean, FullInternational }

public enum CoverType { Comprehensive, ThirdPartyFireAndTheft, ThirdPartyOnly }

public enum Fuel { Petrol, Diesel, Hybrid, Electric, Other }

/// <summary>Checks that every insurer makes, whatever its format.</summary>
public static class ProposalRules {
	/// <summary>How far ahead a policy can start.</summary>
	public const int MAXIMUM_DAYS_AHEAD = 60;

	/// <summary>Why a start date isn't allowed, or null if it is.</summary>
	public static string? CheckStartDate(DateOnly start, DateOnly today) {
		if (start < today) return "The policy can't start in the past.";
		if (start > today.AddDays(MAXIMUM_DAYS_AHEAD)) return $"The policy must start within {MAXIMUM_DAYS_AHEAD} days.";
		return null;
	}

	/// <summary>Why a date of birth isn't allowed, or null if it is.</summary>
	public static string? CheckDateOfBirth(DateOnly dateOfBirth, DateOnly today) {
		if (dateOfBirth > today) return "The date of birth can't be in the future.";
		if (dateOfBirth < today.AddYears(-120)) return "The date of birth is more than 120 years ago.";
		return null;
	}
}
