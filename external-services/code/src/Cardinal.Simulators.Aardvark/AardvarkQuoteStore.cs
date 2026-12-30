using System.Security.Cryptography;

namespace Cardinal.Simulators.Aardvark;

public sealed record AardvarkQuote(string QuoteId, AardvarkRisk Risk, Rating Rating, DateTimeOffset ValidUntil);

public sealed record AardvarkPolicy(string PolicyNumber, string QuoteId, string PaymentReference, DateOnly StartDate, DateOnly EndDate);

public enum ActivationOutcome { Activated, AlreadyActivated, ActivatedWithAnotherPayment, Declined, Expired, NotFound }

/// <summary>
/// Aardvark's quotes and policies, in memory. Activating a quote twice with the same payment reference is
/// safe: the second time returns the same policy, so a client can retry after a timeout.
/// </summary>
public sealed class AardvarkQuoteStore(TimeProvider time) {
	private const string ID_CHARACTERS = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

	private readonly Lock gate = new();
	private readonly Dictionary<string, AardvarkQuote> quotes = new(StringComparer.OrdinalIgnoreCase);
	private readonly Dictionary<string, AardvarkPolicy> policies = new(StringComparer.OrdinalIgnoreCase);

	public TimeSpan QuotesValidFor { get; init; } = TimeSpan.FromDays(30);

	public AardvarkQuote Save(AardvarkRisk risk, Rating rating) {
		var quote = new AardvarkQuote(NewId("AQ-"), risk, rating, time.GetUtcNow() + QuotesValidFor);
		lock (gate) quotes[quote.QuoteId] = quote;
		return quote;
	}

	public AardvarkQuote? Find(string quoteId) {
		lock (gate) return quotes.GetValueOrDefault(quoteId);
	}

	public AardvarkPolicy? PolicyFor(string quoteId) {
		lock (gate) return policies.GetValueOrDefault(quoteId);
	}

	public (ActivationOutcome Outcome, AardvarkQuote? Quote, AardvarkPolicy? Policy) Activate(string quoteId, string paymentReference) {
		lock (gate) {
			if (!quotes.TryGetValue(quoteId, out var quote)) return (ActivationOutcome.NotFound, null, null);
			if (policies.TryGetValue(quote.QuoteId, out var existing)) {
				var outcome = existing.PaymentReference == paymentReference ? ActivationOutcome.AlreadyActivated : ActivationOutcome.ActivatedWithAnotherPayment;
				return (outcome, quote, existing);
			}
			if (quote.Rating is Rejected) return (ActivationOutcome.Declined, quote, null);
			var now = time.GetUtcNow();
			if (now > quote.ValidUntil) return (ActivationOutcome.Expired, quote, null);

			// Cover can't start in the past: a quote activated after its start date starts today.
			var today = DateOnly.FromDateTime(now.UtcDateTime);
			var start = quote.Risk.StartDate < today ? today : quote.Risk.StartDate;
			var policy = new AardvarkPolicy(NewId("AP-"), quote.QuoteId, paymentReference, start, start.AddYears(1).AddDays(-1));
			policies[quote.QuoteId] = policy;
			return (ActivationOutcome.Activated, quote, policy);
		}
	}

	private static string NewId(string prefix) => prefix + RandomNumberGenerator.GetString(ID_CHARACTERS, 10);
}
