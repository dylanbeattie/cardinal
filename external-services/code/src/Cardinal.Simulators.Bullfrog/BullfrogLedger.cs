using System.Security.Cryptography;

namespace Cardinal.Simulators.Bullfrog;

public sealed record LedgerEntry(string Reference, BullfrogRisk Risk, Terms Terms, DateTimeOffset ReceivedAt, DateOnly ValidUntil) {
	public string? PolicyNumber { get; set; }
	public string? PaymentReference { get; set; }
	public DateOnly? StartDate { get; set; }
	public DateOnly? EndDate { get; set; }
}

/// <summary>
/// Every quote Bullfrog has given, and what was bound. Binding twice with the same payment reference returns
/// the same policy, so a client can retry after a timeout.
/// </summary>
public sealed class BullfrogLedger(TimeProvider time) {
	private const string REFERENCE_CHARACTERS = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

	private readonly Lock gate = new();
	private readonly Dictionary<string, LedgerEntry> entries = new(StringComparer.OrdinalIgnoreCase);

	public int QuoteValidDays { get; init; } = 14;

	public LedgerEntry Record(BullfrogRisk risk, Terms terms) {
		var now = time.GetUtcNow();
		var entry = new LedgerEntry(NewReference("BF"), risk, terms, now, DateOnly.FromDateTime(now.UtcDateTime).AddDays(QuoteValidDays));
		lock (gate) entries[entry.Reference] = entry;
		return entry;
	}

	public LedgerEntry? Find(string reference) {
		lock (gate) return entries.GetValueOrDefault(reference);
	}

	/// <summary>Binds the quote, or returns the Bullfrog error code for why it can't.</summary>
	public string? Bind(LedgerEntry entry, string paymentReference) {
		lock (gate) {
			if (entry.PolicyNumber is not null) return entry.PaymentReference == paymentReference ? null : BullfrogCodes.ALREADY_BOUND;
			if (entry.Terms is Refused) return BullfrogCodes.QUOTE_DECLINED;
			var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
			if (today > entry.ValidUntil) return BullfrogCodes.QUOTE_EXPIRED;

			// Cover can't start in the past: a quote bound after its start date starts today.
			var start = entry.Risk.StartDate < today ? today : entry.Risk.StartDate;
			entry.PolicyNumber = NewReference("BFP");
			entry.PaymentReference = paymentReference;
			entry.StartDate = start;
			entry.EndDate = start.AddYears(1).AddDays(-1);
			return null;
		}
	}

	private static string NewReference(string prefix) => prefix + RandomNumberGenerator.GetString(REFERENCE_CHARACTERS, 10);
}
