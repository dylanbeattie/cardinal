using System.Diagnostics;
using AngleSharp.Dom;

namespace Cardinal.TrafficSimulator;

/// <summary>
/// Shops for car insurance, by looking at each page and deciding what to do next. There's no list
/// of URLs, so this works with every episode.
/// </summary>
public class Shopper(TrafficSettings settings, Statistics statistics, Random random) {
	private const int MAXIMUM_LOOKUPS = 4;

	/// <summary>One customer after another, until it's time to stop.</summary>
	public async Task KeepShoppingAsync(TimeSpan delay, CancellationToken cancel) {
		try {
			await Task.Delay(delay, cancel);
			while (true) await VisitAsync(cancel);
		} catch (OperationCanceledException) when (cancel.IsCancellationRequested) {
			// Time to stop.
		}
	}

	/// <summary>One customer's visit, from the home page until they leave.</summary>
	public async Task<Outcome> VisitAsync(CancellationToken cancel) {
		using var browser = new Browser(statistics);
		statistics.Arrive(browser.Step);
		var outcome = Outcome.Failed;
		try {
			outcome = await ShopAsync(browser, cancel);
		} catch (Exception exception) when (exception is not OperationCanceledException) {
			var expected = exception is VisitFailedException;
			statistics.RecordError(expected ? exception.Message : $"Bug in the simulator? {exception}");
			// Don't let a broken site turn us into a denial of service attack.
			await Task.Delay(settings.PollInterval, cancel);
		} finally {
			statistics.Depart(browser.Step);
		}
		statistics.RecordOutcome(outcome);
		return outcome;
	}

	private async Task<Outcome> ShopAsync(Browser browser, CancellationToken cancel) {
		var customer = new Customer(random);
		var page = await browser.GetAsync(settings.Url, cancel);
		if (await LeavesAsync(browser, page, cancel)) return Outcome.Left;

		var clicked = Stopwatch.StartNew();
		page = await SubmitAsync(browser, page, customer, "[name=Registration]", cancel);
		var found = await FindCarAsync(browser, page, customer, clicked, cancel);
		statistics.RecordWait(Wait.Car, clicked.Elapsed);
		if (found is null) return Outcome.GaveUpWaiting;

		page = found;
		if (await LeavesAsync(browser, page, cancel)) return Outcome.Left;
		page = await SubmitAsync(browser, page, customer, "[name=EmailAddress]", cancel);

		found = await PollAsync(browser, page, Stopwatch.StartNew(), cancel);
		if (found is null) return Outcome.GaveUpWaiting;

		page = found;
		if (await LeavesAsync(browser, page, cancel)) return Outcome.Left;
		page = await SubmitAsync(browser, page, customer, "[name=Value]", cancel);
		if (await LeavesAsync(browser, page, cancel)) return Outcome.Left;
		page = await SubmitAsync(browser, page, customer, "[name=DateOfBirth]", cancel);
		if (await LeavesAsync(browser, page, cancel)) return Outcome.Left;

		clicked.Restart();
		page = await SubmitAsync(browser, page, customer, "[name=CoverType]", cancel);
		Arrive(browser, page, Step.Quotes);
		var quotes = await GetQuotesAsync(browser, page, clicked, cancel);
		statistics.RecordWait(Wait.Quotes, clicked.Elapsed);
		if (quotes is null) return Outcome.GaveUpWaiting;

		foreach (var quote in quotes) statistics.RecordQuote(quote.Insurer, quote.Result);
		var cheapest = quotes.Where(quote => quote.Form is not null).MinBy(quote => quote.Price);
		if (cheapest is null) return Outcome.NoQuotes;

		await PauseAsync(cancel);
		if (!Chance(settings.BuyPercent)) return Outcome.DidNotBuy;
		page = await browser.SubmitAsync(
			page,
			cheapest.Form!,
			customer.FillIn(cheapest.Form!, random),
			cancel
		);
		Arrive(browser, page, Step.Payment);
		return await PayAsync(browser, page, cancel);
	}

	/// <summary>Waits for the car, and tries again if Cardinal couldn't find it.</summary>
	private async Task<Page?> FindCarAsync(
		Browser browser,
		Page page,
		Customer customer,
		Stopwatch clicked,
		CancellationToken cancel
	) {
		for (var lookups = 1; ; lookups++) {
			if (await PollAsync(browser, page, clicked, cancel) is not { } found) return null;
			if (found.FindForm("form[action$='/lookup' i]") is not { } form) return found;
			if (lookups == MAXIMUM_LOOKUPS)
				throw new VisitFailedException($"Tried to find the car {lookups} times");
			await PauseAsync(cancel);
			page = await browser.SubmitAsync(found, form, customer.FillIn(form, random), cancel);
		}
	}

	/// <summary>
	/// If the page is waiting for something, checks once a second, and loads the page again when it's
	/// ready, as vehicle-lookup.js does. Returns null if the customer runs out of patience.
	/// </summary>
	private async Task<Page?> PollAsync(
		Browser browser,
		Page page,
		Stopwatch clicked,
		CancellationToken cancel
	) {
		while (true) {
			Arrive(browser, page);
			var vehicle = page.Document.QuerySelector("[data-status-url]");
			var purchase = page.Document.QuerySelector("[data-state-url]");
			if ((vehicle ?? purchase) is null) return page;

			var name = vehicle is null ? "state" : "status";
			var url = new Uri(page.Url, (vehicle ?? purchase)!.GetAttribute($"data-{name}-url")!);
			var before = vehicle is null ? purchase!.GetAttribute("data-state") : "Pending";
			do {
				if (clicked.Elapsed > settings.Patience) return null;
				await Task.Delay(settings.PollInterval, cancel);
			} while (await CheckAsync(browser, url, name, before, cancel) == before);
			page = await browser.GetAsync(page.Url, cancel);
		}
	}

	private static async Task<string?> CheckAsync(
		Browser browser,
		Uri url,
		string name,
		string? before,
		CancellationToken cancel
	) {
		try {
			return await browser.GetValueAsync(url, name, cancel);
		} catch (VisitFailedException) {
			// It's been counted. The scripts on the page try again, so we do too.
			return before;
		}
	}

	/// <summary>
	/// Waits until every insurer has answered, or has run out of time. Returns null if the customer
	/// runs out of patience first.
	/// </summary>
	private async Task<List<QuoteRow>?> GetQuotesAsync(
		Browser browser,
		Page page,
		Stopwatch clicked,
		CancellationToken cancel
	) {
		// Up to 0202, the page has all the quotes on it already.
		var quotes = page.Document.QuerySelector("[data-list-url]");
		if (quotes is null) return QuoteRow.ReadAll(page.Document);

		using var patience = CancellationTokenSource.CreateLinkedTokenSource(cancel);
		var remaining = settings.Patience - clicked.Elapsed;
		patience.CancelAfter(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero);
		await using var watcher = new QuotesWatcher(page.Url);
		try {
			var id = Guid.Parse(quotes.GetAttribute("data-quote-request-id")!);
			await watcher.StartAsync(id, patience.Token);
			var url = new Uri(page.Url, quotes.GetAttribute("data-list-url")!);
			while (true) {
				var list = await browser.GetFragmentAsync(url, patience.Token);
				if (list.QuerySelector(".spinner") is null) return QuoteRow.ReadAll(list);
				await watcher.WaitForChangeAsync(patience.Token);
			}
		} catch (OperationCanceledException) when (!cancel.IsCancellationRequested) {
			return null;
		} catch (Exception exception) when (exception is HttpRequestException or IOException) {
			throw new VisitFailedException("Couldn't connect to the quotes page's updates");
		}
	}

	private async Task<Outcome> PayAsync(Browser browser, Page page, CancellationToken cancel) {
		await PauseAsync(cancel);
		var changesMind = Chance(settings.CancelPercent);
		var clicked = Stopwatch.StartNew();
		page = await browser.SubmitAsync(
			page,
			page.FindForm("button[name=action]")!,
			new Dictionary<string, string> { ["action"] = changesMind ? "cancel" : "confirm" },
			cancel
		);
		if (changesMind) return Outcome.Cancelled;

		var finished = await PollAsync(browser, page, clicked, cancel);
		statistics.RecordWait(Wait.Policy, clicked.Elapsed);
		return finished?.Heading switch {
			null => Outcome.GaveUpWaiting,
			"You're insured!" => Outcome.Insured,
			"You're not insured" => Outcome.Refunded,
			var heading => throw new VisitFailedException($"Paid, but the page said \"{heading}\"")
		};
	}

	/// <summary>Fills in the form with this field in it, and sends it.</summary>
	private async Task<Page> SubmitAsync(
		Browser browser,
		Page page,
		Customer customer,
		string field,
		CancellationToken cancel
	) {
		var form = page.FindForm(field)
			?? throw new VisitFailedException($"Expected {field}, but got \"{page.Heading}\"");
		var next = await browser.SubmitAsync(page, form, customer.FillIn(form, random), cancel);
		if (next.FindForm(field) is not null) throw new VisitFailedException(
			$"Cardinal didn't accept the {page.Step} form. {next.ValidationErrors}"
		);
		Arrive(browser, next);
		return next;
	}

	private void Arrive(Browser browser, Page page, Step? expected = null) {
		if (page.Step is not { } step || (expected is not null && step != expected))
			throw new VisitFailedException($"Didn't expect the page \"{page.Heading}\"");
		statistics.Depart(browser.Step);
		browser.Step = step;
		statistics.Arrive(step);
	}

	private async Task<bool> LeavesAsync(Browser browser, Page page, CancellationToken cancel) {
		Arrive(browser, page);
		await PauseAsync(cancel);
		return Chance(settings.LeavePercent);
	}

	/// <summary>Reads the page, for between half and one and a half times the average.</summary>
	private Task PauseAsync(CancellationToken cancel) {
		var seconds = settings.PauseSeconds * (0.5 + random.NextDouble());
		return Task.Delay(TimeSpan.FromSeconds(seconds), cancel);
	}

	private bool Chance(int percent) => random.Next(100) < percent;
}