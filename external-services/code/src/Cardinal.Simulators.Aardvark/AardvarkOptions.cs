namespace Cardinal.Simulators.Aardvark;

/// <summary>Settings from the "Aardvark" configuration section.</summary>
public sealed class AardvarkOptions {
	public const string SECTION_NAME = "Aardvark";

	/// <summary>The username for HTTP Basic authentication.</summary>
	public string Username { get; set; } = "cardinal";

	/// <summary>The password for HTTP Basic authentication.</summary>
	public string Password { get; set; } = "aardvark-demo-password";

	/// <summary>How long a quote can be bought for.</summary>
	public int QuoteValidDays { get; set; } = 30;
}
