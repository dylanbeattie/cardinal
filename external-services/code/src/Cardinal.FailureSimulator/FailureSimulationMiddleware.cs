using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging;

namespace Cardinal.FailureSimulator;

sealed class FailureSimulationMiddleware(
	RequestDelegate next,
	FailureSettingsStore store,
	IGenerateRandomNumbers dice,
	IFailureResponses responses,
	TimeProvider time,
	ILogger<FailureSimulationMiddleware> logger
) {
	public const string HEADER_NAME = "X-Simulate-Failure";

	public async Task InvokeAsync(HttpContext context) {
		if (context.GetEndpoint()?.Metadata.GetMetadata<SimulateFailuresAttribute>() is null) {
			await next(context);
			return;
		}

		var settings = store.Current;
		var forced = context.Request.Headers[HEADER_NAME].ToString();
		var plan = forced == "" ? FailurePlan.Roll(settings, dice) : FailurePlan.Force(forced, settings, dice);
		if (plan is null) {
			await responses.Failure(
				StatusCodes.Status400BadRequest,
				$"Unknown {HEADER_NAME} value",
				$"'{forced}' isn't one of: {String.Join(", ", FailurePlan.ForceValues)}."
			).ExecuteAsync(context);
			return;
		}

		var request = $"{context.Request.Method} {context.Request.Path}";
		if (plan.Delay > TimeSpan.Zero) {
			logger.LogInformation("Simulating a delay of {Delay} for {Request}", plan.Delay, request);
			await Task.Delay(plan.Delay, time, context.RequestAborted);
		}
		if (plan.Failure != FailureMode.None) logger.LogWarning("Simulating {Failure} for {Request}", plan.Failure, request);

		switch (plan.Failure) {
			case FailureMode.Disconnect:
				context.Abort();
				break;
			case FailureMode.ServerError:
				await responses.Failure(StatusCodes.Status500InternalServerError, "Internal Server Error", "This failure was simulated.").ExecuteAsync(context);
				break;
			case FailureMode.RateLimited:
				context.Response.Headers.RetryAfter = settings.RetryAfterSeconds.ToString();
				await responses.Failure(StatusCodes.Status429TooManyRequests, "Too Many Requests", "This failure was simulated.").ExecuteAsync(context);
				break;
			case FailureMode.Garbage:
				await WriteTruncatedResponse(context);
				break;
			case FailureMode.None:
			default:
				await next(context);
				break;
		}
	}

	// Runs the endpoint into a buffer, then sends only part of what it wrote, so the client
	// gets the right status code and content type, and a body it can't parse.
	private async Task WriteTruncatedResponse(HttpContext context) {
		var originalBody = context.Features.GetRequiredFeature<IHttpResponseBodyFeature>();
		using var buffer = new MemoryStream();
		context.Features.Set<IHttpResponseBodyFeature>(new StreamResponseBodyFeature(buffer));
		try {
			await next(context);
		} finally {
			context.Features.Set(originalBody);
		}

		var body = buffer.ToArray();
		var length = body.Length < 2 ? 0 : dice.Between(1, body.Length - 1);
		context.Response.ContentLength = null;
		await originalBody.Writer.WriteAsync(body.AsMemory(0, length), context.RequestAborted);
	}
}
