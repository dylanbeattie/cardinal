using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace Cardinal.PaymentService;

/// <summary>The API needs the API key as a bearer token. The payment page doesn't: customers use it.</summary>
public sealed class ApiKeyFilter(IOptions<PaymentOptions> options) : IEndpointFilter {
	public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next) {
		var request = context.HttpContext.Request;
		if (AuthenticationHeaderValue.TryParse(request.Headers.Authorization, out var header)
			&& header.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase)
			&& header.Parameter is not null
			&& CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(header.Parameter), Encoding.UTF8.GetBytes(options.Value.ApiKey))) {
			return await next(context);
		}
		context.HttpContext.Response.Headers.WWWAuthenticate = "Bearer realm=\"Cardinal Payments\"";
		return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Unauthorized", detail: "Send your API key as a bearer token.");
	}
}
