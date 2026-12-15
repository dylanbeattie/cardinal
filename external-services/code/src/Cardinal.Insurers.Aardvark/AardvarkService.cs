using System.Text.Json.Serialization;
using Cardinal.FailureSimulator;
using Cardinal.Insurers.Underwriting;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Cardinal.Insurers.Aardvark;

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
		services.AddSingleton(provider => new QuoteBook(provider.GetRequiredService<TimeProvider>(), "AQ-", "AP-") {
			ValidFor = TimeSpan.FromDays(provider.GetRequiredService<IOptions<AardvarkOptions>>().Value.QuoteValidDays)
		});
		services.ConfigureHttpJsonOptions(options => options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull);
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

	private static IResult RequestQuote(QuoteRequest request, QuoteBook book, TimeProvider time) {
		var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
		var errors = new Dictionary<string, string[]>();
		var proposal = AardvarkProposal.From(request, today, errors);
		if (proposal is null) return Results.ValidationProblem(errors);

		var quote = book.Add(proposal, Underwriter.Decide(proposal, AardvarkCodes.Appetite));
		var response = ToResponse(quote, policy: null);
		// A decline isn't an error in the request, but Aardvark reports it with its own status code.
		return quote.Decision is Declined
			? Results.UnprocessableEntity(response)
			: Results.Ok(response);
	}

	private static IResult GetQuote(string quoteId, QuoteBook book) {
		var quote = book.Find(quoteId);
		if (quote is null) return QuoteNotFound(quoteId);
		return Results.Ok(ToResponse(quote, book.PolicyFor(quote.Id)));
	}

	private static IResult Activate(string quoteId, ActivationRequest? request, QuoteBook book) {
		if (string.IsNullOrWhiteSpace(request?.PaymentReference)) {
			return Results.ValidationProblem(new Dictionary<string, string[]> {
				["paymentReference"] = ["The payment reference is required."]
			});
		}

		return book.Activate(quoteId, request.PaymentReference.Trim()) switch {
			Activated { AlreadyActive: true } activated => Results.Ok(ToResponse(activated.Policy)),
			Activated activated => Results.Created($"/api/v1/quotes/{quoteId}", ToResponse(activated.Policy)),
			ActivatedWithAnotherPayment other => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Already activated",
				detail: $"Quote {quoteId} was activated as policy {other.Policy.Number} with a different payment reference."),
			QuoteWasDeclined => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Quote declined",
				detail: $"Quote {quoteId} was declined, so it can't be activated."),
			QuoteExpired expired => Results.Problem(statusCode: StatusCodes.Status410Gone, title: "Quote expired",
				detail: $"Quote {quoteId} expired at {expired.Quote.ExpiresAt:O}. Request a new quote."),
			_ => QuoteNotFound(quoteId)
		};
	}

	private static IResult QuoteNotFound(string quoteId)
		=> Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Quote not found", detail: $"There's no quote {quoteId}.");

	private static QuoteResponse ToResponse(Quote quote, Policy? policy) => quote.Decision switch {
		Quoted quoted => new() {
			QuoteId = quote.Id,
			Status = "QUOTED",
			AnnualPremium = quoted.AnnualPremium,
			CompulsoryExcess = quoted.Excess,
			Currency = "GBP",
			ValidUntil = quote.ExpiresAt,
			PolicyNumber = policy?.Number
		},
		Declined declined => new() {
			QuoteId = quote.Id,
			Status = "DECLINED",
			DeclineCode = declined.Code,
			DeclineReason = declined.Reason,
			ValidUntil = quote.ExpiresAt
		},
		_ => throw new InvalidOperationException($"Unknown decision {quote.Decision}")
	};

	private static PolicyResponse ToResponse(Policy policy) => new() {
		PolicyNumber = policy.Number,
		QuoteId = policy.QuoteId,
		Status = "ACTIVE",
		StartDate = policy.StartDate,
		EndDate = policy.EndDate,
		PaymentReference = policy.PaymentReference
	};
}
