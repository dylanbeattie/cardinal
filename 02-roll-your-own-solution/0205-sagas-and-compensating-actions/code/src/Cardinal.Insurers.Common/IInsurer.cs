using Cardinal.Messages;

namespace Cardinal.Insurers.Common;

/// <summary>Translates between Cardinal and one insurer.</summary>
public interface IInsurer {
	string Name { get; }

	Task<InsurerQuote> GetQuoteAsync(QuoteRequested request, CancellationToken cancel);

	/// <summary>Activates the policy, and returns its number.</summary>
	Task<string> ActivateAsync(PolicyPaidFor policy, CancellationToken cancel);
}

/// <summary>
/// What every insurer's reply is turned into: a price, or a reason for saying no.
/// </summary>
public record InsurerQuote(
	string Reference,
	decimal? AnnualPremium,
	decimal? Excess,
	string? DeclineReason
);