namespace Cardinal.TrafficSimulator;

/// <summary>
/// The things customers wait for. Each one is timed from the click until the answer's on the page,
/// however many requests that takes, so we can compare one episode with another.
/// </summary>
public enum Wait {
	Car,
	Quotes,
	Policy
}