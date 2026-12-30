namespace Cardinal.TrafficSimulator;

/// <summary>How a visit ended.</summary>
public enum Outcome {
	/// <summary>They bought a policy.</summary>
	Insured,

	/// <summary>The insurer couldn't set up the policy, so they got their money back.</summary>
	Refunded,

	/// <summary>They changed their mind on the payment page.</summary>
	Cancelled,

	/// <summary>They got at least one quote, and didn't buy it.</summary>
	DidNotBuy,

	/// <summary>Nobody would give them a quote.</summary>
	NoQuotes,

	/// <summary>They left part way through, for reasons of their own.</summary>
	Left,

	/// <summary>They waited as long as they could for the car, the quotes or the policy.</summary>
	GaveUpWaiting,

	/// <summary>Something went wrong.</summary>
	Failed
}