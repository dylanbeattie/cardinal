using System.ComponentModel.DataAnnotations;
using Cardinal.Messages;

namespace Cardinal.WebApp.Data;

/// <summary>
/// Everything the customer tells us. Each page of the journey fills in a few more properties.
/// </summary>
public class QuoteRequest {
	public Guid Id { get; set; }

	[MaxLength(10)]
	public required string Registration {
		get;
		set => field = value.ToUpperInvariant().Replace(" ", "", StringComparison.Ordinal);
	}

	// From the Vehicle Information Service. Empty until VehicleLookupStatus is Found.
	public VehicleLookupStatus VehicleLookupStatus { get; set; }

	[MaxLength(50)]
	public string? Make { get; set; }

	[MaxLength(100)]
	public string? Model { get; set; }

	[MaxLength(50)]
	public string? Colour { get; set; }

	public FuelType? FuelType { get; set; }

	[MaxLength(50)]
	public string? BodyType { get; set; }

	[MaxLength(50)]
	public string? Transmission { get; set; }

	public int? YearOfManufacture { get; set; }

	/// <summary>In cc. Electric cars don't have one.</summary>
	public int? EngineSizeInCc { get; set; }

	[MaxLength(254)]
	public string? EmailAddress { get; set; }

	public ValuationStatus ValuationStatus { get; set; }

	/// <summary>What the Vehicle Valuation Service thinks the car is worth, in pounds.</summary>
	public int? EstimatedValue { get; set; }

	/// <summary>What the customer says it's worth, in pounds.</summary>
	public int? Value { get; set; }

	// The driver
	[MaxLength(10)]
	public string? Title { get; set; }

	[MaxLength(100)]
	public string? FirstName { get; set; }

	[MaxLength(100)]
	public string? LastName { get; set; }

	public DateOnly? DateOfBirth { get; set; }
	public LicenceType? LicenceType { get; set; }
	public int? LicenceYears { get; set; }

	// The cover
	public CoverType? CoverType { get; set; }
	public int? NoClaimsYears { get; set; }
	public DateOnly? StartDate { get; set; }

	public List<QuoteRound> Rounds { get; set; } = [];
}