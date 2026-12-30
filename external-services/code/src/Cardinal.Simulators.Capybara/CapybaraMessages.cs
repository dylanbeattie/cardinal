using System.Text.Json.Serialization;

namespace Cardinal.Simulators.Capybara;

// Capybara's message formats. Property names are snake_case on the wire. Every response is an envelope,
// with "data" on success and "errors" on failure.

// The envelope always has both: "data" is null when there are errors, even though other null properties are left out.
public sealed record Envelope<T>([property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] T? Data, List<ApiError> Errors);

public sealed record ApiError(string Code, string Message, string? Field = null);

public static class Envelope {
	public static Envelope<T> Of<T>(T data) => new(data, []);

	public static Envelope<object> Failure(params ApiError[] errors) => new(null, [.. errors]);
}

public sealed record QuotationRequest(Policyholder? Policyholder, VehicleDetails? Vehicle, CoverDetails? Cover);

public sealed record Policyholder(
	string? Title,
	string? GivenName,
	string? FamilyName,
	DateOnly? BirthDate,
	string? LicenceKind,
	int? LicenceHeldMonths,
	int? NoClaimsYears
);

public sealed record VehicleDetails(
	string? RegistrationMark,
	string? Make,
	string? Model,
	int? YearOfManufacture,
	int? EngineCapacityCc,
	string? Fuel,
	long? ValueMinor
);

public sealed record CoverDetails(int? Level, DateTimeOffset? StartsAt);

public sealed record Money(long AmountMinor, string Currency);

public sealed record Quotation {
	public required string Id { get; init; }

	/// <summary>quoted, declined or bound.</summary>
	public required string State { get; init; }

	public Money? Premium { get; init; }
	public Money? Excess { get; init; }
	public DeclineDetails? Decline { get; init; }
	public required DateTimeOffset ExpiresAt { get; init; }
	public string? PolicyId { get; init; }
}

public sealed record DeclineDetails(string Code, string Message);

public sealed record PolicyRequest(string? PaymentReference);

public sealed record PolicyDetails(string PolicyId, string QuotationId, string State, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string PaymentReference);

public sealed record TokenResponse(string AccessToken, string TokenType, int ExpiresIn);

public sealed record OAuthError(string Error, string ErrorDescription);
