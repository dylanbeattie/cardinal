namespace Cardinal.WebApp.Configuration;

/// <summary>Settings from the "VehicleInformation" configuration section.</summary>
public class VehicleInformationSettings {
	public const string SECTION_NAME = "VehicleInformation";

	/// <summary>Where the Vehicle Information Service is.</summary>
	public required string Url { get; set; }
}