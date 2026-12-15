using System.Security.Cryptography;

namespace Cardinal.Insurers.Underwriting;

public sealed record Quote(string Id, Proposal Proposal, Decision Decision, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);

public sealed record Policy(string Number, string QuoteId, string PaymentReference, DateOnly StartDate, DateOnly EndDate, DateTimeOffset ActivatedAt);

public abstract record Activation;

/// <summary>The policy is active. <paramref name="AlreadyActive"/> means this was a retry.</summary>
public sealed record Activated(Policy Policy, bool AlreadyActive) : Activation;

public sealed record QuoteNotFound : Activation;

public sealed record QuoteExpired(Quote Quote) : Activation;

public sealed record QuoteWasDeclined(Quote Quote) : Activation;

/// <summary>The quote was activated before, with a different payment.</summary>
public sealed record ActivatedWithAnotherPayment(Policy Policy) : Activation;

/// <summary>
/// An insurer's quotes and policies, in memory. Activating a quote twice with the same payment reference
/// is safe: the second time returns the same policy, so a client can retry after a timeout.
/// </summary>
public sealed class QuoteBook(TimeProvider time, string quotePrefix, string policyPrefix) {
	private const string ID_CHARACTERS = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

	private readonly Lock gate = new();
	private readonly Dictionary<string, Quote> quotes = new(StringComparer.OrdinalIgnoreCase);
	private readonly Dictionary<string, Policy> policies = new(StringComparer.OrdinalIgnoreCase);

	public TimeSpan ValidFor { get; init; } = TimeSpan.FromDays(30);

	public Quote Add(Proposal proposal, Decision decision) {
		var now = time.GetUtcNow();
		var quote = new Quote(NewId(quotePrefix), proposal, decision, now, now + ValidFor);
		lock (gate) quotes[quote.Id] = quote;
		return quote;
	}

	public Quote? Find(string id) {
		lock (gate) return quotes.GetValueOrDefault(id);
	}

	public Policy? PolicyFor(string quoteId) {
		lock (gate) return policies.GetValueOrDefault(quoteId);
	}

	public bool IsExpired(Quote quote) => time.GetUtcNow() > quote.ExpiresAt;

	public Activation Activate(string quoteId, string paymentReference) {
		lock (gate) {
			if (!quotes.TryGetValue(quoteId, out var quote)) return new QuoteNotFound();
			if (policies.TryGetValue(quote.Id, out var existing)) {
				return existing.PaymentReference == paymentReference
					? new Activated(existing, AlreadyActive: true)
					: new ActivatedWithAnotherPayment(existing);
			}
			if (quote.Decision is Declined) return new QuoteWasDeclined(quote);
			if (IsExpired(quote)) return new QuoteExpired(quote);

			var now = time.GetUtcNow();
			var today = DateOnly.FromDateTime(now.UtcDateTime);
			// A policy can't start in the past: one bought after its quoted start date starts today.
			var start = quote.Proposal.StartDate < today ? today : quote.Proposal.StartDate;
			var policy = new Policy(NewId(policyPrefix), quote.Id, paymentReference, start, start.AddYears(1).AddDays(-1), now);
			policies[quote.Id] = policy;
			return new Activated(policy, AlreadyActive: false);
		}
	}

	private static string NewId(string prefix) => prefix + RandomNumberGenerator.GetString(ID_CHARACTERS, 10);
}
