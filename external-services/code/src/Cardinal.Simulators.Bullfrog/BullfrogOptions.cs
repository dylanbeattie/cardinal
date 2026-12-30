namespace Cardinal.Simulators.Bullfrog;

/// <summary>Settings from the "Bullfrog" configuration section.</summary>
public sealed class BullfrogOptions {
	public const string SECTION_NAME = "Bullfrog";

	/// <summary>The bearer token every request must send.</summary>
	public string ApiToken { get; set; } = "bullfrog-demo-token";

	/// <summary>How long Bullfrog takes to work out a quote, so clients have to poll for it.</summary>
	public int QuoteDelaySeconds { get; set; } = 3;

	/// <summary>How long a quote can be bought for.</summary>
	public int QuoteValidDays { get; set; } = 14;
}
