namespace Cardinal.WebApp.Data;

/// <summary>How far we have got with looking up the customer's car.</summary>
public enum VehicleLookupStatus {
	/// <summary>We're still waiting for the Vehicle Information Service.</summary>
	Pending,

	/// <summary>
	/// The service recognised the registration number, and we've saved the car's details.
	/// </summary>
	Found,

	/// <summary>The service says this isn't a valid registration number.</summary>
	InvalidRegistration,

	/// <summary>We tried several times, and never got an answer.</summary>
	Failed
}