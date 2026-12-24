using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Cardinal.Plumbing;

/// <summary>Numbers that tell us whether the plumbing's working.</summary>
public class PlumbingMetrics {
	private readonly Gauge<long> queueDepth;
	private readonly Histogram<double> handlingTime;
	private readonly Counter<long> retries;

	public PlumbingMetrics(IMeterFactory meters) {
		var meter = meters.Create("Cardinal.Plumbing");
		queueDepth = meter.CreateGauge<long>(
			"cardinal.queue.depth",
			description: "Messages that are waiting for somebody to handle them."
		);
		handlingTime = meter.CreateHistogram(
			"cardinal.message.handling_time",
			unit: "s",
			description: "How long it takes to handle a message, whether or not it works.",
			advice: new InstrumentAdvice<double> {
				HistogramBucketBoundaries = [0.01, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 10, 30]
			}
		);
		retries = meter.CreateCounter<long>(
			"cardinal.retries",
			description: "Calls to external services that failed, and that we're trying again."
		);
	}

	public void SetQueueDepth(string queue, long messages)
		=> queueDepth.Record(messages, new KeyValuePair<string, object?>("queue", queue));

	public void MessageHandled(string type, TimeSpan duration, Exception? error)
		=> handlingTime.Record(duration.TotalSeconds, new TagList {
			{ "message_type", type },
			{ "error_type", error?.GetType().Name ?? "none" }
		});

	public void Retried() => retries.Add(1);
}