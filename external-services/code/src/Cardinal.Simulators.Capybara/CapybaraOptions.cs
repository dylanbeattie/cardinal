namespace Cardinal.Simulators.Capybara;

/// <summary>Settings from the "Capybara" configuration section.</summary>
public sealed class CapybaraOptions {
	public const string SECTION_NAME = "Capybara";

	/// <summary>The OAuth client ID.</summary>
	public string ClientId { get; set; } = "cardinal";

	/// <summary>The OAuth client secret.</summary>
	public string ClientSecret { get; set; } = "capybara-demo-secret";

	/// <summary>How long an access token lasts. Set it low to see clients handle expiry.</summary>
	public int TokenLifetimeSeconds { get; set; } = 3600;

	/// <summary>How long a quotation can be bought for.</summary>
	public int QuoteValidDays { get; set; } = 30;
}
