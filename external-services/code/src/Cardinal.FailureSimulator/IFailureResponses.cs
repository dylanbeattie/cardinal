using Microsoft.AspNetCore.Http;

namespace Cardinal.FailureSimulator;

/// <summary>
/// Writes the body of a simulated failure. By default it's problem details JSON. A service with its
/// own format registers its own, after AddFailureSimulation, so that its failures look like its errors.
/// </summary>
public interface IFailureResponses {
	/// <summary>A response with this status code: 500 or 429 for a simulated failure, 400 for a bad X-Simulate-Failure header.</summary>
	IResult Failure(int statusCode, string title, string detail);
}

sealed class ProblemDetailsFailureResponses : IFailureResponses {
	public IResult Failure(int statusCode, string title, string detail) => Problems.Problem(statusCode, detail, title);
}
