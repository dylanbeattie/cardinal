namespace Cardinal.TrafficSimulator;

/// <summary>How long things took. Not safe to use from two threads: see Statistics.</summary>
public class Timings {
	private readonly List<(DateTimeOffset At, TimeSpan Taken)> timings = [];

	public int Count => timings.Count;

	public void Add(DateTimeOffset at, TimeSpan taken) => timings.Add((at, taken));

	/// <summary>
	/// Half of them were no slower than "typical", and 95% were no slower than "slow". Null if there
	/// aren't any.
	/// </summary>
	public (TimeSpan Typical, TimeSpan Slow)? Summarise(DateTimeOffset since) {
		// They're in order, near enough, so stop at the first one that's too old.
		var recent = timings.AsEnumerable().Reverse()
			.TakeWhile(timing => timing.At >= since)
			.Select(timing => timing.Taken)
			.Order()
			.ToList();
		if (recent.Count == 0) return null;
		return (Percentile(recent, 50), Percentile(recent, 95));
	}

	public static TimeSpan Percentile(IReadOnlyList<TimeSpan> sorted, int percent)
		=> sorted[Math.Max(0, (int) Math.Ceiling(sorted.Count * percent / 100.0) - 1)];
}