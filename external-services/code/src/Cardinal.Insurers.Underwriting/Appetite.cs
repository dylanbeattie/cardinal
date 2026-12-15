namespace Cardinal.Insurers.Underwriting;

/// <summary>How one insurer prices risk, and what it won't insure at all.</summary>
public sealed record Appetite {
	/// <summary>The insurer's name: part of the seed for its small, stable variations in price.</summary>
	public required string Name { get; init; }

	/// <summary>The annual premium for an average driver and car, before any factors.</summary>
	public required decimal BasePremium { get; init; }

	/// <summary>Scales the extra charged for drivers under 30: above 1 is more cautious.</summary>
	public decimal YoungDriverLoading { get; init; } = 1m;

	/// <summary>Scales the extra charged for drivers over 70.</summary>
	public decimal OlderDriverLoading { get; init; } = 1m;

	/// <summary>The most a no-claims bonus can take off, as a fraction.</summary>
	public decimal MaximumNoClaimsDiscount { get; init; } = 0.6m;

	/// <summary>The excess every claim pays; drivers under 25 pay more.</summary>
	public decimal CompulsoryExcess { get; init; } = 250m;

	/// <summary>Checked in order: the first that applies declines the proposal.</summary>
	public IReadOnlyList<DeclineRule> DeclineRules { get; init; } = [];
}

/// <summary>A reason not to insure a proposal at all.</summary>
public sealed record DeclineRule(string Code, string Reason, Func<Proposal, bool> Applies);
