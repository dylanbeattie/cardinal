namespace Cardinal.TrafficSimulator;

/// <summary>Times one request. It's an error unless we're told that it succeeded.</summary>
public sealed class RequestTimer(
	Statistics statistics,
	Step step,
	TimeProvider time,
	CancellationToken stopping
) : IDisposable {
	private readonly long started = time.GetTimestamp();

	private bool succeeded;

	public void Succeeded() => succeeded = true;

	public void Dispose() {
		// We stopped it ourselves, so it isn't a fair result either way.
		if (!succeeded && stopping.IsCancellationRequested) return;
		statistics.RecordRequest(step, time.GetElapsedTime(started), succeeded);
	}
}