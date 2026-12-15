using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cardinal.FailureSimulator;
using Cardinal.Insurers.Underwriting;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Cardinal.Insurers.Capybara;

/// <summary>
/// Capybara Insurance: OAuth 2 client credentials, then snake_case JSON in a { data, errors } envelope.
/// </summary>
public static class CapybaraService {
	public static WebApplicationBuilder AddCapybara(this WebApplicationBuilder builder) {
		var services = builder.Services;
		services.AddOpenApi();
		services.AddFailureSimulation(builder.Configuration);
		services.TryAddSingleton(TimeProvider.System);
		services.Configure<CapybaraOptions>(builder.Configuration.GetSection(CapybaraOptions.SECTION_NAME));
		services.AddSingleton<TokenStore>();
		services.AddSingleton<OAuthBearerFilter>();
		services.AddSingleton(provider => new QuoteBook(provider.GetRequiredService<TimeProvider>(), "cq_", "cp_") {
			ValidFor = TimeSpan.FromDays(provider.GetRequiredService<IOptions<CapybaraOptions>>().Value.QuoteValidDays)
		});
		services.ConfigureHttpJsonOptions(options => {
			options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
			options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
		});
		return builder;
	}

	public static WebApplication MapCapybara(this WebApplication app) {
		app.UseFailureSimulation();
		app.MapOpenApi();

		app.MapPost("/oauth/token", IssueToken)
			.DisableAntiforgery()
			.WithFailureSimulation();

		var api = app.MapGroup("/v2")
			.AddEndpointFilter<OAuthBearerFilter>()
			.WithFailureSimulation();
		api.MapPost("/quotations", RequestQuotation);
		api.MapGet("/quotations/{id}", GetQuotation);
		api.MapPost("/quotations/{id}/policy", CreatePolicy);

		app.MapFailureSimulationDashboard();
		return app;
	}

	/// <summary>The OAuth 2 client credentials grant (RFC 6749, section 4.4).</summary>
	private static async Task<IResult> IssueToken(HttpRequest request, TokenStore tokens, IOptions<CapybaraOptions> options) {
		if (!request.HasFormContentType) {
			return OAuthFailure("invalid_request", "Send the request as application/x-www-form-urlencoded.", StatusCodes.Status400BadRequest);
		}
		var form = await request.ReadFormAsync(request.HttpContext.RequestAborted);
		if (form["grant_type"] != "client_credentials") {
			return OAuthFailure("unsupported_grant_type", "Capybara supports only the client_credentials grant.", StatusCodes.Status400BadRequest);
		}

		// The client can authenticate with HTTP Basic, or with client_id and client_secret in the form.
		var (clientId, clientSecret) = BasicCredentials(request) ?? (form["client_id"].ToString(), form["client_secret"].ToString());
		var settings = options.Value;
		if (!Same(clientId, settings.ClientId) || !Same(clientSecret, settings.ClientSecret)) {
			return OAuthFailure("invalid_client", "The client ID or secret is wrong.", StatusCodes.Status401Unauthorized);
		}

		var token = tokens.Issue(TimeSpan.FromSeconds(settings.TokenLifetimeSeconds));
		request.HttpContext.Response.Headers.CacheControl = "no-store";
		return Results.Ok(new TokenResponse(token, "Bearer", settings.TokenLifetimeSeconds));
	}

	private static IResult RequestQuotation(QuotationRequest request, QuoteBook book, TimeProvider time) {
		var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
		var errors = new List<ApiError>();
		var proposal = CapybaraProposal.From(request, today, errors);
		if (proposal is null) return Results.UnprocessableEntity(Envelope.Failure([.. errors]));

		var quote = book.Add(proposal, Underwriter.Decide(proposal, CapybaraCodes.Appetite));
		return Results.Created($"/v2/quotations/{quote.Id}", Envelope.Of(ToQuotation(quote, policy: null)));
	}

	private static IResult GetQuotation(string id, QuoteBook book) {
		var quote = book.Find(id);
		if (quote is null) return NotFound(id);
		return Results.Ok(Envelope.Of(ToQuotation(quote, book.PolicyFor(quote.Id))));
	}

	private static IResult CreatePolicy(string id, PolicyRequest? request, QuoteBook book) {
		if (string.IsNullOrWhiteSpace(request?.PaymentReference)) {
			return Results.UnprocessableEntity(Envelope.Failure(new ApiError("required", "This field is required.", "payment_reference")));
		}

		return book.Activate(id, request.PaymentReference.Trim()) switch {
			Activated { AlreadyActive: true } activated => Results.Ok(Envelope.Of(ToPolicy(activated.Policy))),
			Activated activated => Results.Created($"/v2/quotations/{id}", Envelope.Of(ToPolicy(activated.Policy))),
			ActivatedWithAnotherPayment other => Results.Conflict(Envelope.Failure(new ApiError("already_bound",
				$"Quotation {id} is already policy {other.Policy.Number}, paid with a different payment reference."))),
			QuoteWasDeclined => Results.Conflict(Envelope.Failure(new ApiError("quotation_declined", $"Quotation {id} was declined."))),
			QuoteExpired => Results.Json(Envelope.Failure(new ApiError("quotation_expired", $"Quotation {id} has expired.")), statusCode: StatusCodes.Status410Gone),
			_ => NotFound(id)
		};
	}

	private static IResult NotFound(string id)
		=> Results.NotFound(Envelope.Failure(new ApiError("not_found", $"There's no quotation {id}.")));

	private static IResult OAuthFailure(string error, string description, int statusCode)
		=> Results.Json(new OAuthError(error, description), statusCode: statusCode);

	private static (string, string)? BasicCredentials(HttpRequest request) {
		if (!AuthenticationHeaderValue.TryParse(request.Headers.Authorization, out var header)) return null;
		if (!header.Scheme.Equals("Basic", StringComparison.OrdinalIgnoreCase) || header.Parameter is null) return null;
		try {
			var parts = Encoding.UTF8.GetString(Convert.FromBase64String(header.Parameter)).Split(':', 2);
			return parts.Length == 2 ? (Uri.UnescapeDataString(parts[0]), Uri.UnescapeDataString(parts[1])) : null;
		} catch (FormatException) {
			return null;
		}
	}

	private static bool Same(string a, string b) => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));

	private static Money Pounds(decimal amount) => new((long) Math.Round(amount * 100), "GBP");

	private static Quotation ToQuotation(Quote quote, Policy? policy) => quote.Decision switch {
		Quoted quoted => new() {
			Id = quote.Id,
			State = policy is null ? "quoted" : "bound",
			Premium = Pounds(quoted.AnnualPremium),
			Excess = Pounds(quoted.Excess),
			ExpiresAt = quote.ExpiresAt,
			PolicyId = policy?.Number
		},
		Declined declined => new() {
			Id = quote.Id,
			State = "declined",
			Decline = new(declined.Code, declined.Reason),
			ExpiresAt = quote.ExpiresAt
		},
		_ => throw new InvalidOperationException($"Unknown decision {quote.Decision}")
	};

	private static PolicyDetails ToPolicy(Policy policy) => new(
		policy.Number,
		policy.QuoteId,
		"active",
		new DateTimeOffset(policy.StartDate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
		new DateTimeOffset(policy.EndDate.ToDateTime(new TimeOnly(23, 59, 59)), TimeSpan.Zero),
		policy.PaymentReference
	);
}
