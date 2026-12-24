namespace Cardinal.WebApp.Messaging;

public static class Deadline {
	/// <summary>Sends a message to ourselves, to arrive later.</summary>
	public static SendOptions In(double seconds) {
		var options = new SendOptions();
		options.DelayDeliveryWith(TimeSpan.FromSeconds(seconds));
		options.RouteToThisEndpoint();
		return options;
	}
}