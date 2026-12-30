using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cardinal.FailureSimulator;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Cardinal.Simulators.Capybara;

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
		services.AddSingleton(provider => new QuotationStore(provider.GetRequiredService<TimeProvider>()) {
			QuotationLifetime = TimeSpan.FromDays(provider.GetRequiredService<IOptions<CapybaraOptions>>().Value.QuoteValidDays)
		});
		services.ConfigureHttpJsonOptions(options => {
			options.SerializerOptions.TypeInfoResolverChain.Insert(0, CapybaraJsonContext.Default);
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

	private static IResult RequestQuotation(QuotationRequest request, QuotationStore store, TimeProvider time) {
		var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
		var errors = new List<ApiError>();
		var risk = CapybaraProposal.From(request, today, errors);
		if (risk is null) return Results.UnprocessableEntity(Envelope.Failure([.. errors]));

		var quotation = store.Add(risk, CapybaraPricing.Price(risk));
		return Results.Created($"/v2/quotations/{quotation.Id}", Envelope.Of(ToQuotation(quotation, policy: null)));
	}

	private static IResult GetQuotation(string id, QuotationStore store) {
		var quotation = store.Get(id);
		if (quotation is null) return NotFound(id);
		return Results.Ok(Envelope.Of(ToQuotation(quotation, store.PolicyFor(quotation.Id))));
	}

	private static IResult CreatePolicy(string id, PolicyRequest? request, QuotationStore store) {
		if (String.IsNullOrWhiteSpace(request?.PaymentReference)) {
			return Results.UnprocessableEntity(Envelope.Failure(new ApiError("required", "This field is required.", "payment_reference")));
		}

		var quotation = store.Get(id);
		if (quotation is null) return NotFound(id);
		var paymentReference = request.PaymentReference.Trim();
		if (store.CreatePolicy(quotation, paymentReference) is var (policy, created)) {
			if (policy.PaymentReference != paymentReference) {
				return Results.Conflict(Envelope.Failure(new ApiError("already_bound",
					$"Quotation {id} is already policy {policy.PolicyId}, paid with a different payment reference.")));
			}
			return created
				? Results.Created($"/v2/quotations/{id}", Envelope.Of(ToPolicy(policy)))
				: Results.Ok(Envelope.Of(ToPolicy(policy)));
		}
		if (quotation.Result is Unpriced) return Results.Conflict(Envelope.Failure(new ApiError("quotation_declined", $"Quotation {id} was declined.")));
		return Results.Json(Envelope.Failure(new ApiError("quotation_expired", $"Quotation {id} has expired.")), CapybaraJsonContext.Default.EnvelopeObject, statusCode: StatusCodes.Status410Gone);
	}

	private static IResult NotFound(string id)
		=> Results.NotFound(Envelope.Failure(new ApiError("not_found", $"There's no quotation {id}.")));

	private static IResult OAuthFailure(string error, string description, int statusCode)
		=> Results.Json(new OAuthError(error, description), CapybaraJsonContext.Default.OAuthError, statusCode: statusCode);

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

	private static Money Gbp(long amountMinor) => new(amountMinor, "GBP");

	private static Quotation ToQuotation(StoredQuotation quotation, StoredPolicy? policy) => quotation.Result switch {
		Priced priced => new() {
			Id = quotation.Id,
			State = policy is null ? "quoted" : "bound",
			Premium = Gbp(priced.PremiumMinor),
			Excess = Gbp(priced.ExcessMinor),
			ExpiresAt = quotation.ExpiresAt,
			PolicyId = policy?.PolicyId
		},
		Unpriced unpriced => new() {
			Id = quotation.Id,
			State = "declined",
			Decline = new(unpriced.Code, unpriced.Message),
			ExpiresAt = quotation.ExpiresAt
		},
		_ => throw new InvalidOperationException($"Unknown result {quotation.Result}")
	};

	private static PolicyDetails ToPolicy(StoredPolicy policy) => new(
		policy.PolicyId,
		policy.QuotationId,
		"active",
		new DateTimeOffset(policy.StartsOn.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
		new DateTimeOffset(policy.EndsOn.ToDateTime(new TimeOnly(23, 59, 59)), TimeSpan.Zero),
		policy.PaymentReference
	);
}
