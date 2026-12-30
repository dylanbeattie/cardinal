using Cardinal.WebApp.Data;
using Cardinal.WebApp.Email;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cardinal.WebApp.Tests;

/// <summary>
/// The real web app, running in memory, with its own database, fake external services and no email.
/// </summary>
internal sealed class CardinalApp : WebApplicationFactory<Program> {
	public FakeExternalServices External { get; } = new();
	public FakeMailSender Mail { get; } = new();

	protected override void ConfigureWebHost(IWebHostBuilder builder) {
		// Not Development, which would start the Sass compiler for every test.
		builder.UseEnvironment("Production");
		builder.UseSetting(
			"ConnectionStrings:Cardinal",
			$"Data Source={Guid.NewGuid()};Mode=Memory;Cache=Shared"
		);
		builder.UseSetting("VehicleInformation:TimeoutSeconds", "1");
		builder.UseSetting("VehicleInformation:WaitSeconds", "0.01");
		builder.ConfigureLogging(logging => logging.ClearProviders());
		builder.ConfigureTestServices(services => {
			services.AddSingleton<IMailSender>(Mail);
			services.ConfigureHttpClientDefaults(
				http => http.AddHttpMessageHandler(External.Http.CreateHttpMessageHandler)
			);
		});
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
	/// Waits for the background worker to finish looking up a car, and returns the result.
	/// </summary>
	public async Task<QuoteRequest> WaitForVehicle(Guid id) {
		var cancel = TestContext.Current.CancellationToken;
		for (var i = 0; i < 1000; i++) {
			var quoteRequest = Query(
				db => db.QuoteRequests.Single(quoteRequest => quoteRequest.Id == id)
			);
			if (quoteRequest.VehicleLookupStatus != VehicleLookupStatus.Pending) return quoteRequest;
			await Task.Delay(10, cancel);
		}
		throw new TimeoutException("The vehicle lookup didn't finish.");
	}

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

	/// <summary>Saves a quote for that customer.</summary>
	public Guid SaveQuote(string insurer, string reference, Action<Quote>? change = null) {
		var quote = new Quote {
			QuoteRequestId = SaveRequest(),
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

	public List<Quote> QuotesFor(Guid requestId)
		=> Query(
			db => db.Quotes.AsNoTracking().Where(quote => quote.QuoteRequestId == requestId).ToList()
		);
}