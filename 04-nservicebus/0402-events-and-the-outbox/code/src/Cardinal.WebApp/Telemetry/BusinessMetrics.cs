using System.Diagnostics;
using System.Diagnostics.Metrics;
using Cardinal.WebApp.Data;

namespace Cardinal.WebApp.Telemetry;

/// <summary>Numbers that tell us whether the business is working.</summary>
public class BusinessMetrics {
	private readonly Counter<long> quotesRequested;
	private readonly Histogram<double> insurerResponseTime;
	private readonly Counter<long> policiesSold;
	private readonly Counter<double> paymentsReceived;
	private readonly Counter<double> paymentsRefunded;

	public BusinessMetrics(IMeterFactory meters) {
		var meter = meters.Create("Cardinal.WebApp");
		quotesRequested = meter.CreateCounter<long>(
			"cardinal.quotes.requested",
			description: "Times a customer asked for quotes."
		);
		insurerResponseTime = meter.CreateHistogram(
			"cardinal.insurer.response_time",
			unit: "s",
			description: "How long an insurer took to answer, as the customer sees it.",
			advice: new InstrumentAdvice<double> {
				HistogramBucketBoundaries = [0.25, 0.5, 1, 2, 3, 5, 7.5, 10, 15, 20, 30, 60]
			}
		);
		policiesSold = meter.CreateCounter<long>(
			"cardinal.policies.sold",
			description: "Policies that have been paid for and activated."
		);
		paymentsReceived = meter.CreateCounter<double>(
			"cardinal.payments.received",
			unit: "GBP",
			description: "Money that customers have paid us."
		);
		paymentsRefunded = meter.CreateCounter<double>(
			"cardinal.payments.refunded",
			unit: "GBP",
			description: "Money that we've given back."
		);
	}

	public void QuotesRequested() => quotesRequested.Add(1);

	public void InsurerAnswered(string insurer, QuoteStatus answer, TimeSpan duration)
		=> insurerResponseTime.Record(duration.TotalSeconds, new TagList {
			{ "insurer", insurer },
			{ "answer", answer.ToString() }
		});

	public void PolicySold(string insurer) => policiesSold.Add(1, Insurer(insurer));

	public void PaymentReceived(string insurer, decimal amount)
		=> paymentsReceived.Add((double) amount, Insurer(insurer));

	public void PaymentRefunded(string insurer, decimal amount)
		=> paymentsRefunded.Add((double) amount, Insurer(insurer));

	private static KeyValuePair<string, object?> Insurer(string name) => new("insurer", name);
}