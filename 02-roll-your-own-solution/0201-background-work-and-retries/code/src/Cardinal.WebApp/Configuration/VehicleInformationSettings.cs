namespace Cardinal.WebApp.Configuration;

/// <summary>Settings from the "VehicleInformation" configuration section.</summary>
public class VehicleInformationSettings {
	public const string SECTION_NAME = "VehicleInformation";

	/// <summary>Where the Vehicle Information Service is.</summary>
	public required string Url { get; set; }

	/// <summary>How many times to ask before we give up.</summary>
	public int Attempts { get; set; }

	/// <summary>How long to wait before the second attempt. It doubles each time.</summary>
	public double WaitSeconds { get; set; }

	public TimeSpan Wait => TimeSpan.FromSeconds(WaitSeconds);

	/// <summary>How long the first attempt can take. It doubles each time.</summary>
	public double TimeoutSeconds { get; set; }

	public TimeSpan Timeout => TimeSpan.FromSeconds(TimeoutSeconds);
}