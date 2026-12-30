using System.Net.Http.Headers;

namespace Cardinal.Simulators.Capybara;

/// <summary>Accepts only access tokens issued by Capybara's token endpoint, until they expire.</summary>
public sealed class OAuthBearerFilter(TokenStore tokens) : IEndpointFilter {
	public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next) {
		var request = context.HttpContext.Request;
		if (!AuthenticationHeaderValue.TryParse(request.Headers.Authorization, out var header)
			|| !header.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase)
			|| header.Parameter is null) {
			context.HttpContext.Response.Headers.WWWAuthenticate = "Bearer realm=\"Capybara Insurance\"";
			return Results.Json(Envelope.Failure(new ApiError("unauthenticated", "Send an access token from POST /oauth/token.")), CapybaraJsonContext.Default.EnvelopeObject, statusCode: StatusCodes.Status401Unauthorized);
		}
		if (!tokens.IsValid(header.Parameter)) {
			context.HttpContext.Response.Headers.WWWAuthenticate = "Bearer realm=\"Capybara Insurance\", error=\"invalid_token\", error_description=\"The access token is invalid or has expired.\"";
			return Results.Json(Envelope.Failure(new ApiError("invalid_token", "The access token is invalid or has expired. Get a new one from POST /oauth/token.")), CapybaraJsonContext.Default.EnvelopeObject, statusCode: StatusCodes.Status401Unauthorized);
		}
		return await next(context);
	}
}
