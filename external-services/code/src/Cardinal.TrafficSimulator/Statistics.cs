namespace Cardinal.TrafficSimulator;

/// <summary>Counts everything that every customer does. Safe to use from any thread.</summary>
public class Statistics(TimeProvider time, CancellationToken stopping = default) {
	private readonly Lock gate = new();
	private readonly DateTimeOffset started = time.GetUtcNow();
	private readonly Dictionary<Step, int> customers = [];
	private readonly Dictionary<Step, int> failedRequests = [];
	private readonly Dictionary<Step, Timings> requests = [];
	private readonly Dictionary<Wait, Timings> waits = [];
	private readonly Dictionary<Outcome, int> outcomes = [];
	private readonly Dictionary<(string Insurer, QuoteResult Result), int> quotes = [];
	private readonly Dictionary<string, int> errors = [];

	public RequestTimer StartRequest(Step step) => new(this, step, time, stopping);

	public void RecordRequest(Step step, TimeSpan taken, bool succeeded) {
		lock (gate) {
			Find(requests, step).Add(time.GetUtcNow(), taken);
			if (!succeeded) Increment(failedRequests, step);
		}
	}

	public void Arrive(Step step) {
		lock (gate) Increment(customers, step);
	}

	public void Depart(Step step) {
		lock (gate) customers[step]--;
	}

	public void RecordWait(Wait wait, TimeSpan taken) {
		lock (gate) Find(waits, wait).Add(time.GetUtcNow(), taken);
	}

	public void RecordQuote(string insurer, QuoteResult result) {
		lock (gate) Increment(quotes, (insurer, result));
	}

	public void RecordError(string message) {
		lock (gate) Increment(errors, message);
	}

	public void RecordOutcome(Outcome outcome) {
		lock (gate) Increment(outcomes, outcome);
	}

	/// <summary>
	/// A copy of the numbers. The counts are for the whole run, but the times can be for the last few
	/// seconds, so that we can see things change.
	/// </summary>
	public Snapshot TakeSnapshot(TimeSpan? window = null) {
		lock (gate) {
			var now = time.GetUtcNow();
			var since = window is null ? started : now - window.Value;
			return new(
				now - started,
				Enum.GetValues<Step>().Select(step => new StepSnapshot(
					step,
					customers.GetValueOrDefault(step),
					Find(requests, step).Count,
					failedRequests.GetValueOrDefault(step),
					Find(requests, step).Summarise(since)
				)).ToList(),
				Enum.GetValues<Wait>().Select(wait => new WaitSnapshot(
					wait,
					Find(waits, wait).Count,
					Find(waits, wait).Summarise(since)
				)).ToList(),
				new Dictionary<Outcome, int>(outcomes),
				new Dictionary<(string, QuoteResult), int>(quotes),
				errors.OrderByDescending(error => error.Value).ToList()
			);
		}
	}

	private static Timings Find<T>(Dictionary<T, Timings> timings, T key) where T : notnull {
		if (!timings.TryGetValue(key, out var found)) timings[key] = found = new();
		return found;
	}

	private static void Increment<T>(Dictionary<T, int> counts, T key) where T : notnull
		=> counts[key] = counts.GetValueOrDefault(key) + 1;
}