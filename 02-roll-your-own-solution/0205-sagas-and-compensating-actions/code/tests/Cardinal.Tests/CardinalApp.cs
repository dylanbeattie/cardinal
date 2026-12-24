using Cardinal.Messages;
using Cardinal.Plumbing;
using Cardinal.WebApp.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cardinal.Tests;

/// <summary>
/// The real web app, running in memory, with its own database, fake external services and no email.
/// </summary>
internal sealed class CardinalApp : WebApplicationFactory<Program> {
	public FakeExternalServices External { get; } = new();
	public FakeMessageBus Bus { get; } = new();

	// Tests use a database in memory, which vanishes when its last connection closes, so we hold one
	// open.
	private readonly SqliteConnection connection = new(
		$"Data Source={Guid.NewGuid()};Mode=Memory;Cache=Shared"
	);

	public CardinalApp() => connection.Open();

	protected override void ConfigureWebHost(IWebHostBuilder builder) {
		// Not Development, which would start the Sass compiler for every test.
		builder.UseEnvironment("Production");
		builder.UseSetting("ConnectionStrings:Cardinal", connection.ConnectionString);
		builder.ConfigureLogging(logging => logging.ClearProviders());
		builder.ConfigureTestServices(services => {
			services.AddSingleton<IMessageBus>(Bus);
			// Don't start our background work. There's no RabbitMQ here, and tests say when each thing
			// happens.
			foreach (var worker in services.Where(IsOurBackgroundWork).ToList()) services.Remove(worker);
			services.ConfigureHttpClientDefaults(
				http => http.AddHttpMessageHandler(External.Http.CreateHttpMessageHandler)
			);
		});
	}

	private static bool IsOurBackgroundWork(ServiceDescriptor service)
		=> service.ServiceType == typeof(IHostedService)
			&& service.ImplementationType?.Namespace is { } name
			&& name.StartsWith("Cardinal.", StringComparison.Ordinal);

	/// <summary>A browser that doesn't follow redirects, so tests can check where they go.</summary>
	public HttpClient CreateBrowser()
		=> CreateClient(new() { AllowAutoRedirect = false, BaseAddress = new("https://localhost") });

	/// <summary>A controller, ready for a test to call its action methods directly.</summary>
	public T CreateController<T>() where T : Controller {
		var services = Services.CreateScope().ServiceProvider;
		var controller = ActivatorUtilities.CreateInstance<T>(services);
		var context = new DefaultHttpContext { RequestServices = services };
		context.Request.Scheme = "https";
		context.Request.Host = new("localhost");
		context.SetEndpoint(new(null, null, "test")); // so that Url uses endpoint routing
		controller.ControllerContext = new() { HttpContext = context, RouteData = new() };
		controller.Url = services.GetRequiredService<IUrlHelperFactory>()
			.GetUrlHelper(controller.ControllerContext);
		return controller;
	}

	/// <summary>Runs a query against the app's database.</summary>
	public T Query<T>(Func<CardinalDbContext, T> query) {
		using var scope = Services.CreateScope();
		return query(scope.ServiceProvider.GetRequiredService<CardinalDbContext>());
	}

	/// <summary>Gives the app a message, as if it had come from RabbitMQ.</summary>
	public async Task Receive<T>(T message) {
		await using var scope = Services.CreateAsyncScope();
		await scope.ServiceProvider
			.GetRequiredService<IMessageHandler<T>>()
			.HandleAsync(message, TestContext.Current.CancellationToken);
	}

	/// <summary>Saves a customer who's filled in every page and is ready to ask for quotes.</summary>
	public Guid SaveRequest(Action<QuoteRequest>? change = null) {
		var request = new QuoteRequest {
			Registration = "AB12CDE",
			VehicleStatus = VehicleStatus.Found,
			Make = "SEAT",
			Model = "IBIZA",
			Colour = "Black",
			FuelType = "Petrol",
			BodyType = "Hatchback",
			Transmission = "Manual",
			YearOfManufacture = 2012,
			EngineSize = 1198,
			EmailAddress = "alex@example.com",
			ValuationStatus = ValuationStatus.Found,
			EstimatedValue = 2125,
			Value = 2125,
			Title = "Ms",
			FirstName = "Alex",
			LastName = "Example",
			DateOfBirth = new(1985, 6, 15),
			LicenceType = LicenceType.FullUk,
			LicenceYears = 15
		};
		change?.Invoke(request);
		return Query(db => {
			db.QuoteRequests.Add(request);
			db.SaveChanges();
			return request.Id;
		});
	}

	/// <summary>Saves a customer who's asked for quotes, and is waiting for the answers.</summary>
	public QuoteRound SaveRound(Action<QuoteRound>? change = null) {
		var round = new QuoteRound {
			QuoteRequestId = SaveRequest(),
			StartedAt = DateTime.UtcNow,
			InsurersAsked = 3,
			Deadline = DateTime.UtcNow.AddSeconds(30)
		};
		change?.Invoke(round);
		return Query(db => {
			db.QuoteRounds.Add(round);
			db.SaveChanges();
			return round;
		});
	}

	/// <summary>Saves a quote for that customer.</summary>
	public Guid SaveQuote(string insurer, string reference, Action<Quote>? change = null) {
		var round = SaveRound();
		var quote = new Quote {
			QuoteRequestId = round.QuoteRequestId,
			QuoteRoundId = round.Id,
			Insurer = insurer,
			Reference = reference,
			AnnualPremium = 207.52m,
			Excess = 250
		};
		change?.Invoke(quote);
		return Query(db => {
			db.Quotes.Add(quote);
			db.SaveChanges();
			return quote.Id;
		});
	}

	/// <summary>Saves a customer who's part of the way through buying Aardvark's policy.</summary>
	public Guid SavePurchase(PurchaseState state, Action<Purchase>? change = null) {
		var purchase = new Purchase {
			QuoteId = SaveQuote("Aardvark", "AQ-1"),
			Attempt = 1,
			State = state,
			PaymentSessionId = "ps_1",
			PaymentUrl = FakeExternalServices.PAYMENT_PAGE,
			PaymentReference = state is PurchaseState.Starting or PurchaseState.AwaitingPayment
				? null
				: "pay_1"
		};
		change?.Invoke(purchase);
		return Query(db => {
			db.Purchases.Add(purchase);
			db.SaveChanges();
			return purchase.Id;
		});
	}

	public List<Quote> QuotesFor(Guid requestId)
		=> Query(
			db => db.Quotes.AsNoTracking().Where(quote => quote.QuoteRequestId == requestId).ToList()
		);

	protected override void Dispose(bool disposing) {
		base.Dispose(disposing);
		connection.Dispose();
	}
}