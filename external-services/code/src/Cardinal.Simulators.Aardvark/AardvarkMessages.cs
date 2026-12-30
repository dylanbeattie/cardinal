namespace Cardinal.Simulators.Aardvark;

// Aardvark's message formats. Every request property is nullable, so a missing one gets a validation
// error that names it, rather than a generic "can't read the request".

public sealed record QuoteRequest(Driver? Driver, Vehicle? Vehicle, Cover? Cover);

public sealed record Driver(
	string? Title,
	string? FirstName,
	string? LastName,
	DateOnly? DateOfBirth,
	string? LicenceType,
	int? LicenceHeldYears,
	int? NoClaimsBonusYears
);

public sealed record Vehicle(
	string? Registration,
	string? Make,
	string? Model,
	int? YearOfManufacture,
	decimal? EngineSizeLitres,
	string? FuelType,
	decimal? Value
);

public sealed record Cover(string? Type, DateOnly? StartDate);

public sealed record QuoteResponse {
	public required string QuoteId { get; init; }

	/// <summary>QUOTED or DECLINED.</summary>
	public required string Status { get; init; }

	public decimal? AnnualPremium { get; init; }
	public decimal? CompulsoryExcess { get; init; }
	public string? Currency { get; init; }
	public string? DeclineCode { get; init; }
	public string? DeclineReason { get; init; }
	public required DateTimeOffset ValidUntil { get; init; }

	/// <summary>Set once the quote has been bought.</summary>
	public string? PolicyNumber { get; init; }
}

public sealed record ActivationRequest(string? PaymentReference);

public sealed record PolicyResponse {
	public required string PolicyNumber { get; init; }
	public required string QuoteId { get; init; }
	public required string Status { get; init; }
	public required DateOnly StartDate { get; init; }
	public required DateOnly EndDate { get; init; }
	public required string PaymentReference { get; init; }
}
