using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace Cardinal.Simulators.Aardvark;

/// <summary>HTTP Basic authentication: one username and password, from configuration.</summary>
public sealed class BasicAuthenticationFilter(IOptions<AardvarkOptions> options) : IEndpointFilter {
	public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next) {
		if (IsAuthenticated(context.HttpContext.Request)) return await next(context);
		context.HttpContext.Response.Headers.WWWAuthenticate = "Basic realm=\"Aardvark Insurance\", charset=\"UTF-8\"";
		return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Unauthorized",
			detail: "Send your Aardvark username and password with HTTP Basic authentication.");
	}

	private bool IsAuthenticated(HttpRequest request) {
		if (!AuthenticationHeaderValue.TryParse(request.Headers.Authorization, out var header)) return false;
		if (!header.Scheme.Equals("Basic", StringComparison.OrdinalIgnoreCase) || header.Parameter is null) return false;

		string credentials;
		try {
			credentials = Encoding.UTF8.GetString(Convert.FromBase64String(header.Parameter));
		} catch (FormatException) {
			return false;
		}
		var expected = $"{options.Value.Username}:{options.Value.Password}";
		return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(credentials), Encoding.UTF8.GetBytes(expected));
	}
}
