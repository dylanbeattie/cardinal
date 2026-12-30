namespace Cardinal.Simulators.Bullfrog;

/// <summary>Bullfrog's codes: short, and upper case.</summary>
public static class BullfrogCodes {
	public const string DATE_FORMAT = "dd/MM/yyyy";

	public static readonly string[] LicenceCodes = ["F", "A", "P", "E", "X", "I"];
	public static readonly string[] FuelCodes = ["P", "D", "H", "E", "O"];
	public static readonly string[] CoverCodes = ["C", "TPFT", "TPO"];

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

	// Bullfrog's decline codes.
	public const string UNDER_21 = "D01";
	public const string ENGINE_TOO_BIG = "D02";
}
