namespace Cardinal.WebApp.Data;

/// <summary>How far we have got with finding out what the customer's car is worth.</summary>
public enum ValuationStatus {
	/// <summary>We're still waiting for the Vehicle Valuation Service.</summary>
	LookingUp,

	Found,

	/// <summary>
	/// We never got an answer. The customer can tell us what the car's worth instead.
	/// </summary>
	Unavailable
}