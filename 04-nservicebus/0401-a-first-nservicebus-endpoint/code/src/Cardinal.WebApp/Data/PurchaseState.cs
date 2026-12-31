namespace Cardinal.WebApp.Data;

/// <summary>Where a purchase has got to, and so what we're waiting for.</summary>
public enum PurchaseState {
	/// <summary>We're setting up the payment.</summary>
	Starting,

	/// <summary>Waiting for the customer.</summary>
	AwaitingPayment,

	/// <summary>They've paid. Waiting for the insurer.</summary>
	Activating,

	/// <summary>
	/// The insurer let us down. Waiting for the payment service to return the money.
	/// </summary>
	Refunding,

	/// <summary>The customer is insured.</summary>
	Completed,

	/// <summary>
	/// The customer changed their mind, or never came back. Nobody has paid anything.
	/// </summary>
	Cancelled,

	/// <summary>The customer isn't insured, and they've got their money back.</summary>
	Refunded
}