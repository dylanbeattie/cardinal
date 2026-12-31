using Cardinal.Messages;
using Cardinal.Plumbing;
using Cardinal.Tests.Containers;
using Cardinal.WebApp.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NServiceBus.Testing;
using NServiceBus.TransactionalSession;

namespace Cardinal.Tests;

/// <summary>
/// The real web app, running in memory, with its own database, fake external services and no email.
/// </summary>
/// <param name="rabbitmq">Sends real messages, if there is one. Most tests don't need to.</param>
internal sealed class CardinalApp(RabbitMqFixture? rabbitmq = null)
	: WebApplicationFactory<Program> {

	private readonly string database = PostgresFixture.NewDatabase();

	public FakeExternalServices External { get; } = new();
	public FakeMessageBus Bus { get; } = new();

	protected override void ConfigureWebHost(IWebHostBuilder builder) {
		// Not Development, which would start the Sass compiler for every test.
		builder.UseEnvironment("Production");
		builder.UseSetting("ConnectionStrings:cardinal", database);
		builder.UseSetting(
			"ConnectionStrings:rabbitmq",
			rabbitmq?.ConnectionString ?? "amqp://not-used"
		);
		if (rabbitmq is not null) {
			builder.UseSetting("RabbitMq:ManagementUrl", rabbitmq.ManagementUrl);
		}
		builder.ConfigureLogging(logging => logging.ClearProviders());
		builder.ConfigureTestServices(services => {
			services.ConfigureHttpClientDefaults(
				http => http.AddHttpMessageHandler(External.Http.CreateHttpMessageHandler)
			);
			if (rabbitmq is not null) return;
			// Don't start any background work. Tests say when each thing happens.
			foreach (var worker in services.Where(IsBackgroundWork).ToList()) services.Remove(worker);
			services.AddScoped<ITransactionalSession>(_ => new FakeSession(Bus, database));
			services.AddSingleton<IMessageSession>(Bus);
			services.AddSingleton<IMessageBus>(Bus);
		});
	}

	private static bool IsBackgroundWork(ServiceDescriptor service) {
		if (service.ServiceType != typeof(IHostedService)) return false;
		var name = service.ImplementationType?.Namespace
			?? service.ImplementationFactory?.Method.DeclaringType?.FullName
			?? "";
		return name.StartsWith("Cardinal.", StringComparison.Ordinal)
			|| name.StartsWith("NServiceBus.", StringComparison.Ordinal);
	}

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

	/// <summary>
	/// Gives a message to every handler for it, in one transaction, as if it had come from RabbitMQ.
	/// It might be one of our own handlers, or NServiceBus's.
	/// </summary>
	public async Task Receive<T>(T message) {
		await using var scope = Services.CreateAsyncScope();
		if (scope.ServiceProvider.GetService<IMessageHandler<T>>() is { } ours) {
			var cancel = TestContext.Current.CancellationToken;
			await scope.ServiceProvider
				.GetRequiredService<IInbox>()
				.HandleOnceAsync(Guid.NewGuid(), () => ours.HandleAsync(message, cancel), cancel);
			return;
		}
		var db = scope.ServiceProvider.GetRequiredService<CardinalDbContext>();
		var context = new TestableMessageHandlerContext();
		await using var transaction = await db.Database.BeginTransactionAsync();
		foreach (var type in handlers.Where(type => type.IsAssignableTo(typeof(IHandleMessages<T>)))) {
			var handler = ActivatorUtilities.CreateInstance(scope.ServiceProvider, type);
			await ((IHandleMessages<T>) handler).Handle(message, context);
		}
		await transaction.CommitAsync();
		Bus.KeepAll(context);
	}

	private static readonly Type[] handlers = typeof(CardinalDbContext).Assembly.GetTypes()
		.Where(type => type is { IsClass: true, IsAbstract: false })
		.ToArray();

	/// <summary>Saves a customer who's filled in every page and is ready to ask for quotes.</summary>
	public Guid SaveRequest(Action<QuoteRequest>? change = null) {
		var quoteRequest = new QuoteRequest {
			Registration = "AB12CDE",
			VehicleLookupStatus = VehicleLookupStatus.Found,
			Make = "SEAT",
			Model = "IBIZA",
			Colour = "Black",
			FuelType = FuelType.Petrol,
			BodyType = "Hatchback",
			Transmission = "Manual",
			YearOfManufacture = 2012,
			EngineSizeInCc = 1198,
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
		change?.Invoke(quoteRequest);
		return Query(db => {
			db.QuoteRequests.Add(quoteRequest);
			db.SaveChanges();
			return quoteRequest.Id;
		});
	}

	/// <summary>Saves a customer who's asked for quotes, and is waiting for the answers.</summary>
	public QuoteRound SaveRound(Action<QuoteRound>? change = null) {
		var round = new QuoteRound {
			QuoteRequestId = SaveRequest(),
			StartedAt = DateTime.UtcNow,
			InsurersAsked = ["Aardvark", "Bullfrog", "Capybara"],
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
}