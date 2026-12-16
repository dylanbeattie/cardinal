namespace Cardinal.FailureSimulator;

/// <summary>
/// How often a service misbehaves. Bound from the "FailureSimulation" configuration section,
/// and changed at runtime from the dashboard.
/// </summary>
/// <remarks>
/// The four failure percentages share one roll of the dice, so they add up: 10% disconnects
/// and 20% server errors means 30% of requests fail. Their total can't be more than 100.
/// The delay has its own roll, so a request can be slow and then fail as well.
/// The properties have setters, not init, because the configuration binding source generator (which
/// the services need for Native AOT) only binds properties it can set.
/// </remarks>
public sealed record FailureSettings {
	public const string SECTION_NAME = "FailureSimulation";

	/// <summary>The chance (0-100) that a request is delayed before it's handled.</summary>
	public int DelayPercent { get; set; }

	/// <summary>The shortest delay, in milliseconds.</summary>
	public int MinDelayMilliseconds { get; set; } = 500;

	/// <summary>The longest delay, in milliseconds.</summary>
	public int MaxDelayMilliseconds { get; set; } = 5000;

	/// <summary>The chance (0-100) that the connection is dropped with no response at all.</summary>
	public int DisconnectPercent { get; set; }

	/// <summary>The chance (0-100) of a 500 Internal Server Error.</summary>
	public int ServerErrorPercent { get; set; }

	/// <summary>The chance (0-100) of a 429 Too Many Requests.</summary>
	public int RateLimitedPercent { get; set; }

	/// <summary>The Retry-After value, in seconds, sent with a 429.</summary>
	public int RetryAfterSeconds { get; set; } = 10;

	/// <summary>The chance (0-100) that a successful response body is cut off partway through.</summary>
	public int GarbagePercent { get; set; }

	public int TotalFailurePercent => DisconnectPercent + ServerErrorPercent + RateLimitedPercent + GarbagePercent;

	/// <summary>Returns the problems with these settings, keyed by property name. Empty if they're valid.</summary>
	public Dictionary<string, string[]> Validate() {
		var errors = new Dictionary<string, string[]>();
		void Check(bool valid, string name, string message) {
			if (!valid) errors[name] = [message];
		}

		Check(DelayPercent is >= 0 and <= 100, nameof(DelayPercent), "Must be from 0 to 100.");
		Check(DisconnectPercent is >= 0 and <= 100, nameof(DisconnectPercent), "Must be from 0 to 100.");
		Check(ServerErrorPercent is >= 0 and <= 100, nameof(ServerErrorPercent), "Must be from 0 to 100.");
		Check(RateLimitedPercent is >= 0 and <= 100, nameof(RateLimitedPercent), "Must be from 0 to 100.");
		Check(GarbagePercent is >= 0 and <= 100, nameof(GarbagePercent), "Must be from 0 to 100.");
		Check(MinDelayMilliseconds >= 0, nameof(MinDelayMilliseconds), "Can't be negative.");
		Check(MaxDelayMilliseconds >= MinDelayMilliseconds, nameof(MaxDelayMilliseconds), "Can't be less than the minimum delay.");
		Check(RetryAfterSeconds >= 0, nameof(RetryAfterSeconds), "Can't be negative.");
		if (errors.Count == 0) Check(TotalFailurePercent <= 100, nameof(TotalFailurePercent), "The failure percentages can't add up to more than 100.");
		return errors;
	}
}
