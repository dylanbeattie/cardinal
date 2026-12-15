using Cardinal.Insurers.Underwriting;

namespace Cardinal.Insurers.Bullfrog;

/// <summary>Bullfrog's codes: short, and upper case.</summary>
public static class BullfrogCodes {
	public const string DATE_FORMAT = "dd/MM/yyyy";

	public static readonly Dictionary<string, LicenceType> LicenceCodes = new(StringComparer.Ordinal) {
		["F"] = LicenceType.FullUk,
		["A"] = LicenceType.FullUkAutomatic,
		["P"] = LicenceType.ProvisionalUk,
		["E"] = LicenceType.FullEu,
		["X"] = LicenceType.FullEuropean,
		["I"] = LicenceType.FullInternational
	};

	public static readonly Dictionary<string, Fuel> FuelCodes = new(StringComparer.Ordinal) {
		["P"] = Fuel.Petrol,
		["D"] = Fuel.Diesel,
		["H"] = Fuel.Hybrid,
		["E"] = Fuel.Electric,
		["O"] = Fuel.Other
	};

	public static readonly Dictionary<string, CoverType> CoverCodes = new(StringComparer.Ordinal) {
		["C"] = CoverType.Comprehensive,
		["TPFT"] = CoverType.ThirdPartyFireAndTheft,
		["TPO"] = CoverType.ThirdPartyOnly
	};

	// Bullfrog's error codes. Apart from authentication, every error is an HTTP 200 with Status="ERROR".
	public const string MALFORMED_XML = "E100";
	public const string MISSING_FIELD = "E101";
	public const string INVALID_VALUE = "E102";
	public const string UNKNOWN_REFERENCE = "E201";
	public const string QUOTE_EXPIRED = "E202";
	public const string QUOTE_DECLINED = "E203";
	public const string ALREADY_BOUND = "E204";
	public const string QUOTE_NOT_READY = "E205";
	public const string UNAUTHORISED = "E401";

	// Simulated failures keep their HTTP status codes, and use them as their error codes too.
	public const string BAD_SIMULATION_HEADER = "E400";
	public const string RATE_LIMITED = "E429";
	public const string SERVER_ERROR = "E500";

	public static readonly Appetite Appetite = new() {
		Name = "Bullfrog",
		BasePremium = 480m,
		YoungDriverLoading = 0.8m,
		OlderDriverLoading = 1.3m,
		MaximumNoClaimsDiscount = 0.65m,
		CompulsoryExcess = 300m,
		DeclineRules = [
			new("D01", "Bullfrog doesn't insure drivers under 21.", p => p.DriverAge < 21),
			new("D02", "Bullfrog doesn't insure engines of 3,000cc or more.", p => p.EngineCc >= 3000)
		]
	};
}
