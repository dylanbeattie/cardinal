namespace Cardinal.TrafficSimulator;

/// <summary>All the numbers at one moment, for the dashboard to show.</summary>
public record Snapshot(
	TimeSpan Elapsed,
	IReadOnlyList<StepSnapshot> Steps,
	IReadOnlyList<WaitSnapshot> Waits,
	IReadOnlyDictionary<Outcome, int> Outcomes,
	IReadOnlyDictionary<(string Insurer, QuoteResult Result), int> Quotes,
	IReadOnlyList<KeyValuePair<string, int>> Errors
) {
	public int Visits => Outcomes.Values.Sum();
}