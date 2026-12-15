namespace Cardinal.FailureSimulator;

public enum FailureMode {
	None,
	Disconnect,
	ServerError,
	RateLimited,
	Garbage
}

/// <summary>What happens to one request: how long to wait first, and then how to fail, if at all.</summary>
public sealed record FailurePlan(TimeSpan Delay, FailureMode Failure) {
	public static readonly FailurePlan None = new(TimeSpan.Zero, FailureMode.None);

	/// <summary>Rolls the dice: once for the delay, then once for the failure.</summary>
	public static FailurePlan Roll(FailureSettings settings, IGenerateRandomNumbers dice) {
		var delay = dice.Percentile() < settings.DelayPercent ? RandomDelay(settings, dice) : TimeSpan.Zero;
		return new(delay, PickFailure(settings, dice.Percentile()));
	}

	/// <summary>
	/// The plan for an X-Simulate-Failure header value, or null if the value isn't one we know.
	/// </summary>
	public static FailurePlan? Force(string value, FailureSettings settings, IGenerateRandomNumbers dice) => value.Trim().ToLowerInvariant() switch {
		"none" => None,
		"delay" => new(RandomDelay(settings, dice), FailureMode.None),
		"disconnect" => new(TimeSpan.Zero, FailureMode.Disconnect),
		"server-error" => new(TimeSpan.Zero, FailureMode.ServerError),
		"rate-limited" => new(TimeSpan.Zero, FailureMode.RateLimited),
		"garbage" => new(TimeSpan.Zero, FailureMode.Garbage),
		_ => null
	};

	public static readonly string[] ForceValues = ["none", "delay", "disconnect", "server-error", "rate-limited", "garbage"];

	private static TimeSpan RandomDelay(FailureSettings settings, IGenerateRandomNumbers dice)
		=> TimeSpan.FromMilliseconds(dice.Between(settings.MinDelayMilliseconds, settings.MaxDelayMilliseconds));

	// Each failure takes the next slice of the 0-99 range: with 10% disconnects and 20% server
	// errors, a roll of 0-9 disconnects, 10-29 is a server error, and 30-99 succeeds.
	private static FailureMode PickFailure(FailureSettings settings, int roll) {
		(int Percent, FailureMode Mode)[] slices = [
			(settings.DisconnectPercent, FailureMode.Disconnect),
			(settings.ServerErrorPercent, FailureMode.ServerError),
			(settings.RateLimitedPercent, FailureMode.RateLimited),
			(settings.GarbagePercent, FailureMode.Garbage)
		];
		foreach (var (percent, mode) in slices) {
			if (roll < percent) return mode;
			roll -= percent;
		}
		return FailureMode.None;
	}
}
