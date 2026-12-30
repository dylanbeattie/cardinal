using System.Text.Json.Serialization;
using Cardinal.FailureSimulator;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Cardinal.Simulators.Aardvark;

/// <summary>Aardvark Insurance: JSON, HTTP Basic authentication, and a quote in the response.</summary>
public static class AardvarkService {
	public static WebApplicationBuilder AddAardvark(this WebApplicationBuilder builder) {
		var services = builder.Services;
		services.AddOpenApi();
		services.AddProblemDetails();
		services.AddFailureSimulation(builder.Configuration);
		services.TryAddSingleton(TimeProvider.System);
		services.Configure<AardvarkOptions>(builder.Configuration.GetSection(AardvarkOptions.SECTION_NAME));
		services.AddSingleton<BasicAuthenticationFilter>();
		services.AddSingleton(provider => new AardvarkQuoteStore(provider.GetRequiredService<TimeProvider>()) {
			QuotesValidFor = TimeSpan.FromDays(provider.GetRequiredService<IOptions<AardvarkOptions>>().Value.QuoteValidDays)
		});
		services.ConfigureHttpJsonOptions(options => {
			options.SerializerOptions.TypeInfoResolverChain.Insert(0, AardvarkJsonContext.Default);
			options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
		});
		return builder;
	}

	public static WebApplication MapAardvark(this WebApplication app) {
		app.UseFailureSimulation();
		app.MapOpenApi();

		var api = app.MapGroup("/api/v1")
			.AddEndpointFilter<BasicAuthenticationFilter>()
			.WithFailureSimulation();
		api.MapPost("/quotes", RequestQuote);
		api.MapGet("/quotes/{quoteId}", GetQuote);
		api.MapPost("/quotes/{quoteId}/activate", Activate);

		app.MapFailureSimulationDashboard();
		return app;
	}

	private static IResult RequestQuote(QuoteRequest request, AardvarkQuoteStore store, TimeProvider time) {
		var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
		var errors = new Dictionary<string, string[]>();
		var risk = AardvarkProposal.From(request, today, errors);
		if (risk is null) return Results.ValidationProblem(errors);

		var quote = store.Save(risk, AardvarkRating.Rate(risk));
		var response = ToResponse(quote, policy: null);
		// A decline isn't an error in the request, but Aardvark reports it with its own status code.
		return quote.Rating is Rejected
			? Results.UnprocessableEntity(response)
			: Results.Ok(response);
	}

	private static IResult GetQuote(string quoteId, AardvarkQuoteStore store) {
		var quote = store.Find(quoteId);
		if (quote is null) return QuoteNotFound(quoteId);
		return Results.Ok(ToResponse(quote, store.PolicyFor(quote.QuoteId)));
	}

	private static IResult Activate(string quoteId, ActivationRequest? request, AardvarkQuoteStore store) {
		if (String.IsNullOrWhiteSpace(request?.PaymentReference)) {
			return Results.ValidationProblem(new Dictionary<string, string[]> {
				["paymentReference"] = ["The payment reference is required."]
			});
		}

		var (outcome, quote, policy) = store.Activate(quoteId, request.PaymentReference.Trim());
		return outcome switch {
			ActivationOutcome.Activated => Results.Created($"/api/v1/quotes/{quoteId}", ToResponse(policy!)),
			ActivationOutcome.AlreadyActivated => Results.Ok(ToResponse(policy!)),
			ActivationOutcome.ActivatedWithAnotherPayment => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Already activated",
				detail: $"Quote {quoteId} was activated as policy {policy!.PolicyNumber} with a different payment reference."),
			ActivationOutcome.Declined => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Quote declined",
				detail: $"Quote {quoteId} was declined, so it can't be activated."),
			ActivationOutcome.Expired => Results.Problem(statusCode: StatusCodes.Status410Gone, title: "Quote expired",
				detail: $"Quote {quoteId} expired at {quote!.ValidUntil:O}. Request a new quote."),
			_ => QuoteNotFound(quoteId)
		};
	}

	private static IResult QuoteNotFound(string quoteId)
		=> Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Quote not found", detail: $"There's no quote {quoteId}.");

	private static QuoteResponse ToResponse(AardvarkQuote quote, AardvarkPolicy? policy) => quote.Rating switch {
		Accepted accepted => new() {
			QuoteId = quote.QuoteId,
			Status = "QUOTED",
			AnnualPremium = accepted.AnnualPremium,
			CompulsoryExcess = accepted.CompulsoryExcess,
			Currency = "GBP",
			ValidUntil = quote.ValidUntil,
			PolicyNumber = policy?.PolicyNumber
		},
		Rejected rejected => new() {
			QuoteId = quote.QuoteId,
			Status = "DECLINED",
			DeclineCode = rejected.Code,
			DeclineReason = rejected.Reason,
			ValidUntil = quote.ValidUntil
		},
		_ => throw new InvalidOperationException($"Unknown rating {quote.Rating}")
	};

	private static PolicyResponse ToResponse(AardvarkPolicy policy) => new() {
		PolicyNumber = policy.PolicyNumber,
		QuoteId = policy.QuoteId,
		Status = "ACTIVE",
		StartDate = policy.StartDate,
		EndDate = policy.EndDate,
		PaymentReference = policy.PaymentReference
	};
}
