namespace Cardinal.PaymentService;

/// <summary>Settings from the "Payments" configuration section.</summary>
public sealed class PaymentOptions {
	public const string SECTION_NAME = "Payments";

	/// <summary>The API key, sent as a bearer token.</summary>
	public string ApiKey { get; set; } = "cardinal-payments-demo-key";

	/// <summary>How long a customer has to pay before the session expires.</summary>
	public int SessionLifetimeMinutes { get; set; } = 30;
}
