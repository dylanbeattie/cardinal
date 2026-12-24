namespace Cardinal.WebApp.Models;

// The parts we need of each external service's JSON replies. Bullfrog replies in XML, so it isn't
// here.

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

public record ValuationReply(int EstimatedValue);

public record AardvarkQuoteReply(
	string QuoteId,
	decimal? AnnualPremium,
	decimal? CompulsoryExcess,
	string? DeclineReason
);
public record AardvarkPolicyReply(string PolicyNumber);

public record CapybaraTokenReply(string AccessToken);
public record CapybaraReply<T>(T Data);
public record CapybaraQuotation(
	string Id,
	CapybaraMoney? Premium,
	CapybaraMoney? Excess,
	CapybaraDecline? Decline
);
public record CapybaraMoney(long AmountMinor);
public record CapybaraDecline(string Message);
public record CapybaraPolicy(string PolicyId);

public record PaymentSessionReply(
	string Id,
	string Status,
	string PaymentUrl,
	string? PaymentReference
);