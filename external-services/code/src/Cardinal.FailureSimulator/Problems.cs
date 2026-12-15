using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace Cardinal.FailureSimulator;

// Problem details responses, written with the library's own JSON context. Results.Problem uses
// the host's JSON options, which fails in a host that uses only source-generated JSON (AOT).
static class Problems {
	private const string CONTENT_TYPE = "application/problem+json";

	public static IResult Problem(int statusCode, string? detail = null, string? title = null) {
		var problem = new ProblemDetails {
			Status = statusCode,
			Title = title ?? ReasonPhrases.GetReasonPhrase(statusCode),
			Detail = detail
		};
		return Results.Json(problem, FailureJsonContext.Default.ProblemDetails, CONTENT_TYPE, statusCode);
	}

	public static IResult ValidationProblem(Dictionary<string, string[]> errors) {
		var problem = new HttpValidationProblemDetails(errors) {
			Status = StatusCodes.Status400BadRequest,
			Title = "One or more validation errors occurred."
		};
		return Results.Json(problem, FailureJsonContext.Default.HttpValidationProblemDetails, CONTENT_TYPE, problem.Status);
	}
}
