using Cardinal.FailureSimulator;

namespace Cardinal.Simulators.Bullfrog;

/// <summary>
/// Simulated failures in Bullfrog's own XML. They keep their real status codes (500, 429): Bullfrog
/// sends its own errors as 200, but a failure is a failure.
/// </summary>
public sealed class BullfrogFailureResponses : IFailureResponses {
	public IResult Failure(int statusCode, string title, string detail)
		=> BullfrogXml.Error($"E{statusCode}", $"{title}: {detail}", statusCode);
}
