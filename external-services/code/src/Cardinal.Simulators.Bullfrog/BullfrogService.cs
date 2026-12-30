using System.Xml.Linq;
using Cardinal.FailureSimulator;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Cardinal.Simulators.Bullfrog;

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
		services.AddSingleton(provider => new BullfrogLedger(provider.GetRequiredService<TimeProvider>()) {
			QuoteValidDays = provider.GetRequiredService<IOptions<BullfrogOptions>>().Value.QuoteValidDays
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

	private static async Task<IResult> RequestQuote(HttpRequest request, BullfrogLedger ledger, TimeProvider time) {
		var xml = await BullfrogXml.ReadAsync(request);
		if (xml is null) return BullfrogXml.Error(BullfrogCodes.MALFORMED_XML, "The request body isn't well-formed XML.");

		BullfrogRisk risk;
		try {
			risk = BullfrogProposal.From(xml, DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime));
		} catch (BullfrogRequestException e) {
			return BullfrogXml.Error(e.Error.Code, e.Error.Message);
		}

		var entry = ledger.Record(risk, BullfrogRater.Rate(risk));
		var location = $"/quotes/{entry.Reference}";
		return BullfrogXml.Xml(
			new XElement("Response",
				new XAttribute("Status", "ACCEPTED"),
				new XElement("Reference", entry.Reference),
				new XElement("Location", location)
			),
			StatusCodes.Status202Accepted,
			location
		);
	}

	private static IResult GetQuote(string reference, BullfrogLedger ledger, TimeProvider time, IOptions<BullfrogOptions> options) {
		var entry = ledger.Find(reference);
		if (entry is null) return BullfrogXml.Error(BullfrogCodes.UNKNOWN_REFERENCE, $"There's no quote {reference}.");
		if (!IsReady(entry, time, options.Value)) {
			return BullfrogXml.Xml(new XElement("Response",
				new XAttribute("Status", "PENDING"),
				new XElement("Reference", entry.Reference),
				new XElement("RetryAfterSeconds", 1)
			));
		}

		return BullfrogXml.Xml(entry.Terms switch {
			Offered offered => new XElement("Response",
				new XAttribute("Status", entry.PolicyNumber is null ? "QUOTED" : "BOUND"),
				new XElement("Reference", entry.Reference),
				new XElement("PremiumPence", offered.PremiumPence),
				new XElement("ExcessPence", offered.ExcessPence),
				new XElement("ValidUntil", BullfrogXml.Date(entry.ValidUntil)),
				entry.PolicyNumber is null ? null : new XElement("PolicyNumber", entry.PolicyNumber)
			),
			Refused refused => new XElement("Response",
				new XAttribute("Status", "DECLINED"),
				new XElement("Reference", entry.Reference),
				new XElement("DeclineCode", refused.DeclineCode),
				new XElement("DeclineReason", refused.DeclineReason)
			),
			_ => throw new InvalidOperationException($"Unknown terms {entry.Terms}")
		});
	}

	private static async Task<IResult> Bind(string reference, HttpRequest request, BullfrogLedger ledger, TimeProvider time, IOptions<BullfrogOptions> options) {
		var xml = await BullfrogXml.ReadAsync(request);
		if (xml is null) return BullfrogXml.Error(BullfrogCodes.MALFORMED_XML, "The request body isn't well-formed XML.");
		var payment = xml.Element("PaymentReference")?.Value.Trim();
		if (xml.Name != "BindRequest" || String.IsNullOrEmpty(payment)) {
			return BullfrogXml.Error(BullfrogCodes.MISSING_FIELD, "Send <BindRequest><PaymentReference>...</PaymentReference></BindRequest>.");
		}

		var entry = ledger.Find(reference);
		if (entry is null) return BullfrogXml.Error(BullfrogCodes.UNKNOWN_REFERENCE, $"There's no quote {reference}.");
		if (!IsReady(entry, time, options.Value)) return BullfrogXml.Error(BullfrogCodes.QUOTE_NOT_READY, $"Quote {reference} isn't ready yet.");

		return ledger.Bind(entry, payment) switch {
			null => BullfrogXml.Xml(new XElement("Response",
				new XAttribute("Status", "BOUND"),
				new XElement("Reference", entry.Reference),
				new XElement("PolicyNumber", entry.PolicyNumber),
				new XElement("StartDate", BullfrogXml.Date(entry.StartDate!.Value)),
				new XElement("EndDate", BullfrogXml.Date(entry.EndDate!.Value))
			)),
			BullfrogCodes.ALREADY_BOUND => BullfrogXml.Error(BullfrogCodes.ALREADY_BOUND,
				$"Quote {reference} is already bound as policy {entry.PolicyNumber}, with a different payment reference."),
			BullfrogCodes.QUOTE_DECLINED => BullfrogXml.Error(BullfrogCodes.QUOTE_DECLINED, $"Quote {reference} was declined."),
			var code => BullfrogXml.Error(code, $"Quote {reference} has expired.")
		};
	}

	private static bool IsReady(LedgerEntry entry, TimeProvider time, BullfrogOptions options)
		=> time.GetUtcNow() >= entry.ReceivedAt.AddSeconds(options.QuoteDelaySeconds);
}
