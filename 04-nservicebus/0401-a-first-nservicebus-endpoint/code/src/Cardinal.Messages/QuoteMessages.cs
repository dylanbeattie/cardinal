using NServiceBus;

namespace Cardinal.Messages;

/// <summary>
/// Everything an insurer needs to give us a price, in Cardinal's own words and units.
/// </summary>
/// <param name="RoundId">Goes in every reply, so we know what it's a reply to.</param>
public record QuoteRequested(
	Guid RoundId,
	CarDetails Car,
	DriverDetails Driver,
	CoverDetails Cover
) : IEvent;

/// <param name="EngineSizeInCc">In cc. Null if the car's electric.</param>
/// <param name="Value">In pounds.</param>
public record CarDetails(
	string Registration,
	string Make,
	string Model,
	FuelType FuelType,
	int YearOfManufacture,
	int? EngineSizeInCc,
	int Value
);

public record DriverDetails(
	string Title,
	string FirstName,
	string LastName,
	DateOnly DateOfBirth,
	LicenceType LicenceType,
	int LicenceYears
);

public record CoverDetails(CoverType CoverType, int NoClaimsYears, DateOnly StartDate);

/// <param name="Reference">The insurer's own ID for this quote.</param>
/// <param name="AnnualPremium">In pounds.</param>
/// <param name="Excess">In pounds.</param>
public record QuoteReceived(
	Guid RoundId,
	string Insurer,
	string Reference,
	decimal AnnualPremium,
	decimal Excess
) : IEvent;

/// <summary>The insurer won't insure this customer.</summary>
public record QuoteDeclined(Guid RoundId, string Insurer, string Reason) : IEvent;

/// <summary>We tried several times, and never got an answer from this insurer.</summary>
public record QuoteFailed(Guid RoundId, string Insurer) : IEvent;

/// <summary>
/// There's something new for the customer to see. The web app publishes this, and subscribes to it.
/// </summary>
public record QuotesChanged(Guid QuoteRequestId) : IEvent;