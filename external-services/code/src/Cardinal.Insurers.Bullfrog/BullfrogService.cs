using System.Xml.Linq;
using Cardinal.FailureSimulator;
using Cardinal.Insurers.Underwriting;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Cardinal.Insurers.Bullfrog;

/// <summary>
/// Bullfrog Insurance: XML, a bearer token, and quotes that take a few seconds to work out, so a client
/// sends a request, then polls until the quote is ready.
/// </summary>
public static class BullfrogService {
	public static WebApplicationBuilder AddBullfrog(this WebApplicationBuilder builder) {
		var services = builder.Services;
		services.AddOpenApi();
		services.AddFailureSimulation(builder.Configuration);
		services.AddSingleton<IFailureResponses, BullfrogFailureResponses>();
		services.TryAddSingleton(TimeProvider.System);
		services.Configure<BullfrogOptions>(builder.Configuration.GetSection(BullfrogOptions.SECTION_NAME));
		services.AddSingleton<BearerTokenFilter>();
		services.AddSingleton(provider => new QuoteBook(provider.GetRequiredService<TimeProvider>(), "BF", "BFP") {
			ValidFor = TimeSpan.FromDays(provider.GetRequiredService<IOptions<BullfrogOptions>>().Value.QuoteValidDays)
		});
		return builder;
	}

	public static WebApplication MapBullfrog(this WebApplication app) {
		app.UseFailureSimulation();
		app.MapOpenApi();

		var api = app.MapGroup("/quotes")
			.AddEndpointFilter<BearerTokenFilter>()
			.WithFailureSimulation();
		api.MapPost("", RequestQuote);
		api.MapGet("/{reference}", GetQuote);
		api.MapPost("/{reference}/bind", Bind);

		app.MapFailureSimulationDashboard();
		return app;
	}

	private static async Task<IResult> RequestQuote(HttpRequest request, QuoteBook book, TimeProvider time) {
		var xml = await BullfrogXml.ReadAsync(request);
		if (xml is null) return BullfrogXml.Error(BullfrogCodes.MALFORMED_XML, "The request body isn't well-formed XML.");

		Proposal proposal;
		try {
			proposal = BullfrogProposal.From(xml, DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime));
		} catch (BullfrogRequestException e) {
			return BullfrogXml.Error(e.Error.Code, e.Error.Message);
		}

		var quote = book.Add(proposal, Underwriter.Decide(proposal, BullfrogCodes.Appetite));
		var location = $"/quotes/{quote.Id}";
		return BullfrogXml.Xml(
			new XElement("Response",
				new XAttribute("Status", "ACCEPTED"),
				new XElement("Reference", quote.Id),
				new XElement("Location", location)
			),
			StatusCodes.Status202Accepted,
			location
		);
	}

	private static IResult GetQuote(string reference, QuoteBook book, TimeProvider time, IOptions<BullfrogOptions> options) {
		var quote = book.Find(reference);
		if (quote is null) return BullfrogXml.Error(BullfrogCodes.UNKNOWN_REFERENCE, $"There's no quote {reference}.");
		if (!IsReady(quote, time, options.Value)) {
			return BullfrogXml.Xml(new XElement("Response",
				new XAttribute("Status", "PENDING"),
				new XElement("Reference", quote.Id),
				new XElement("RetryAfterSeconds", 1)
			));
		}

		var policy = book.PolicyFor(quote.Id);
		return BullfrogXml.Xml(quote.Decision switch {
			Quoted quoted => new XElement("Response",
				new XAttribute("Status", policy is null ? "QUOTED" : "BOUND"),
				new XElement("Reference", quote.Id),
				new XElement("PremiumPence", BullfrogXml.Pence(quoted.AnnualPremium)),
				new XElement("ExcessPence", BullfrogXml.Pence(quoted.Excess)),
				new XElement("ValidUntil", BullfrogXml.Date(DateOnly.FromDateTime(quote.ExpiresAt.UtcDateTime))),
				policy is null ? null : new XElement("PolicyNumber", policy.Number)
			),
			Declined declined => new XElement("Response",
				new XAttribute("Status", "DECLINED"),
				new XElement("Reference", quote.Id),
				new XElement("DeclineCode", declined.Code),
				new XElement("DeclineReason", declined.Reason)
			),
			_ => throw new InvalidOperationException($"Unknown decision {quote.Decision}")
		});
	}

	private static async Task<IResult> Bind(string reference, HttpRequest request, QuoteBook book, TimeProvider time, IOptions<BullfrogOptions> options) {
		var xml = await BullfrogXml.ReadAsync(request);
		if (xml is null) return BullfrogXml.Error(BullfrogCodes.MALFORMED_XML, "The request body isn't well-formed XML.");
		var payment = xml.Element("PaymentReference")?.Value.Trim();
		if (xml.Name != "BindRequest" || string.IsNullOrEmpty(payment)) {
			return BullfrogXml.Error(BullfrogCodes.MISSING_FIELD, "Send <BindRequest><PaymentReference>...</PaymentReference></BindRequest>.");
		}

		var quote = book.Find(reference);
		if (quote is null) return BullfrogXml.Error(BullfrogCodes.UNKNOWN_REFERENCE, $"There's no quote {reference}.");
		if (!IsReady(quote, time, options.Value)) return BullfrogXml.Error(BullfrogCodes.QUOTE_NOT_READY, $"Quote {reference} isn't ready yet.");

		return book.Activate(reference, payment) switch {
			Activated activated => BullfrogXml.Xml(new XElement("Response",
				new XAttribute("Status", "BOUND"),
				new XElement("Reference", activated.Policy.QuoteId),
				new XElement("PolicyNumber", activated.Policy.Number),
				new XElement("StartDate", BullfrogXml.Date(activated.Policy.StartDate)),
				new XElement("EndDate", BullfrogXml.Date(activated.Policy.EndDate))
			)),
			ActivatedWithAnotherPayment other => BullfrogXml.Error(BullfrogCodes.ALREADY_BOUND,
				$"Quote {reference} is already bound as policy {other.Policy.Number}, with a different payment reference."),
			QuoteWasDeclined => BullfrogXml.Error(BullfrogCodes.QUOTE_DECLINED, $"Quote {reference} was declined."),
			QuoteExpired => BullfrogXml.Error(BullfrogCodes.QUOTE_EXPIRED, $"Quote {reference} has expired."),
			_ => BullfrogXml.Error(BullfrogCodes.UNKNOWN_REFERENCE, $"There's no quote {reference}.")
		};
	}

	private static bool IsReady(Quote quote, TimeProvider time, BullfrogOptions options)
		=> time.GetUtcNow() >= quote.CreatedAt.AddSeconds(options.QuoteDelaySeconds);
}
