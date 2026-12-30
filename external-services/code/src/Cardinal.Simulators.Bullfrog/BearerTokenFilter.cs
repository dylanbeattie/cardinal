using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace Cardinal.Simulators.Bullfrog;

/// <summary>Bearer token authentication, with one long-lived token from configuration.</summary>
public sealed class BearerTokenFilter(IOptions<BullfrogOptions> options) : IEndpointFilter {
	public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next) {
		if (IsAuthenticated(context.HttpContext.Request)) return await next(context);
		context.HttpContext.Response.Headers.WWWAuthenticate = "Bearer realm=\"Bullfrog Insurance\"";
		return BullfrogXml.Error(BullfrogCodes.UNAUTHORISED, "Send your Bullfrog API token as a bearer token.", StatusCodes.Status401Unauthorized);
	}

	private bool IsAuthenticated(HttpRequest request) {
		if (!AuthenticationHeaderValue.TryParse(request.Headers.Authorization, out var header)) return false;
		if (!header.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase) || header.Parameter is null) return false;
		return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(header.Parameter), Encoding.UTF8.GetBytes(options.Value.ApiToken));
	}
}
