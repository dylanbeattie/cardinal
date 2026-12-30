using Cardinal.TrafficSimulator;

namespace Cardinal.ExternalServices.Tests.Traffic;

public class ShopperTests {
	private readonly Statistics statistics = new(TimeProvider.System);

	private async Task<Outcome> VisitAsync(
		StubCardinal cardinal,
		Action<TrafficSettings>? change = null
	) {
		var settings = new TrafficSettings {
			Url = cardinal.Url,
			PauseSeconds = 0,
			PollSeconds = 0.01,
			PatienceSeconds = 20,
			BuyPercent = 100,
			CancelPercent = 0,
			LeavePercent = 0
		};
		change?.Invoke(settings);
		var shopper = new Shopper(settings, statistics, new(1));
		return await shopper.VisitAsync(TestContext.Current.CancellationToken);
	}

	private string FindError() => statistics.TakeSnapshot().Errors.ShouldHaveSingleItem().Key;

	[Fact]
	public async Task A_customer_waits_for_every_quote_and_buys_the_cheapest() {
		await using var cardinal = await new StubCardinal().StartAsync();
		(await VisitAsync(cardinal)).ShouldBe(Outcome.Insured);
		cardinal.Watching.ShouldBe(StubCardinal.Id);
		cardinal.Bought.ShouldBe("bullfrog");

		var snapshot = statistics.TakeSnapshot();
		snapshot.Errors.ShouldBeEmpty();
		snapshot.Steps.ShouldAllBe(step => step.Customers == 0 && step.Errors == 0);
		snapshot.Waits.ShouldAllBe(wait => wait.Count == 1);
		snapshot.Quotes.ShouldBe(new Dictionary<(string, QuoteResult), int> {
			[("Aardvark", QuoteResult.Quoted)] = 1,
			[("Bullfrog", QuoteResult.Quoted)] = 1,
			[("Capybara", QuoteResult.Declined)] = 1,
			[("Dormouse", QuoteResult.TooLate)] = 1
		}, ignoreOrder: true);
	}

	[Fact]
	public async Task Some_customers_change_their_minds() {
		await using var cardinal = await new StubCardinal().StartAsync();
		(await VisitAsync(cardinal, s => s.CancelPercent = 100)).ShouldBe(Outcome.Cancelled);
		(await VisitAsync(cardinal, s => s.BuyPercent = 0)).ShouldBe(Outcome.DidNotBuy);
		(await VisitAsync(cardinal, s => s.LeavePercent = 100)).ShouldBe(Outcome.Left);
	}

	[Fact]
	public async Task A_form_that_is_rejected_ends_the_visit() {
		await using var cardinal = await new StubCardinal { RejectsDrivers = true }.StartAsync();
		(await VisitAsync(cardinal)).ShouldBe(Outcome.Failed);
		FindError().ShouldBe("Cardinal didn't accept the Driver form. Check your date of birth.");
	}

	[Fact]
	public async Task A_server_error_ends_the_visit() {
		await using var cardinal = await new StubCardinal { CoverIsBroken = true }.StartAsync();
		(await VisitAsync(cardinal)).ShouldBe(Outcome.Failed);
		FindError().ShouldBe("POST /quote/{id}/cover: HTTP 500");
		statistics.TakeSnapshot().Steps.Single(step => step.Step == Step.Cover).Errors.ShouldBe(1);
	}

	[Fact]
	public async Task A_car_that_is_never_found_ends_the_visit() {
		await using var cardinal = await new StubCardinal { CarIsNeverFound = true }.StartAsync();
		(await VisitAsync(cardinal)).ShouldBe(Outcome.Failed);
		FindError().ShouldBe("Tried to find the car 4 times");
		cardinal.Lookups.ShouldBe(4);
	}

	[Fact]
	public async Task Nobody_waits_for_ever_for_a_car() {
		await using var cardinal = await new StubCardinal { LookupNeverFinishes = true }.StartAsync();
		(await VisitAsync(cardinal, s => s.PatienceSeconds = 0.5)).ShouldBe(Outcome.GaveUpWaiting);
	}

	[Fact]
	public async Task Nobody_waits_for_ever_for_quotes() {
		await using var cardinal = await new StubCardinal { QuotesNeverArrive = true }.StartAsync();
		(await VisitAsync(cardinal, s => s.PatienceSeconds = 1)).ShouldBe(Outcome.GaveUpWaiting);
		statistics.TakeSnapshot().Quotes.ShouldBeEmpty();
	}

	[Fact]
	public async Task If_the_site_is_down_it_is_an_error() {
		var cardinal = await new StubCardinal().StartAsync();
		var url = cardinal.Url;
		await cardinal.DisposeAsync();
		var settings = new TrafficSettings { Url = url, PollSeconds = 0.01 };
		var shopper = new Shopper(settings, statistics, new(1));
		var outcome = await shopper.VisitAsync(TestContext.Current.CancellationToken);
		outcome.ShouldBe(Outcome.Failed);
		FindError().ShouldBe("GET /: ConnectionError");
	}
}