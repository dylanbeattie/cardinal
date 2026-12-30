using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace Cardinal.Simulators.Capybara;

public sealed record StoredQuotation(string Id, CapybaraRisk Risk, PricingResult Result, DateTimeOffset ExpiresAt);

public sealed record StoredPolicy(string PolicyId, string QuotationId, string PaymentReference, DateOnly StartsOn, DateOnly EndsOn);

/// <summary>
/// Capybara's quotations and policies, in memory. Creating a policy twice with the same payment reference
/// returns the same policy, so a client can retry after a timeout.
/// </summary>
public sealed class QuotationStore(TimeProvider time) {
	private const string ID_CHARACTERS = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

	private readonly ConcurrentDictionary<string, StoredQuotation> quotations = new(StringComparer.OrdinalIgnoreCase);
	private readonly ConcurrentDictionary<string, StoredPolicy> policies = new(StringComparer.OrdinalIgnoreCase);
	private readonly Lock policyGate = new();

	public TimeSpan QuotationLifetime { get; init; } = TimeSpan.FromDays(30);

	public StoredQuotation Add(CapybaraRisk risk, PricingResult result) {
		var quotation = new StoredQuotation(NewId("cq_"), risk, result, time.GetUtcNow() + QuotationLifetime);
		quotations[quotation.Id] = quotation;
		return quotation;
	}

	public StoredQuotation? Get(string id) => quotations.GetValueOrDefault(id);

	public StoredPolicy? PolicyFor(string quotationId) => policies.GetValueOrDefault(quotationId);

	public bool HasExpired(StoredQuotation quotation) => time.GetUtcNow() > quotation.ExpiresAt;

	/// <summary>The policy, and whether this call created it; or null if the quotation can't become a policy.</summary>
	public (StoredPolicy Policy, bool Created)? CreatePolicy(StoredQuotation quotation, string paymentReference) {
		lock (policyGate) {
			if (policies.TryGetValue(quotation.Id, out var existing)) return (existing, false);
			if (quotation.Result is not Priced || HasExpired(quotation)) return null;

			// A policy can't start in the past: one bought after its quoted start date starts today.
			var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
			var start = quotation.Risk.StartsOn < today ? today : quotation.Risk.StartsOn;
			var policy = new StoredPolicy(NewId("cp_"), quotation.Id, paymentReference, start, start.AddYears(1).AddDays(-1));
			policies[quotation.Id] = policy;
			return (policy, true);
		}
	}

	private static string NewId(string prefix) => prefix + RandomNumberGenerator.GetString(ID_CHARACTERS, 10);
}
