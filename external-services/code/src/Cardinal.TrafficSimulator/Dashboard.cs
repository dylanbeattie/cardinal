using Spectre.Console;
using Spectre.Console.Rendering;

namespace Cardinal.TrafficSimulator;

/// <summary>Shows the numbers in the console, while we're running and at the end.</summary>
public class Dashboard(TrafficSettings settings, Statistics statistics, IAnsiConsole console) {
	private const int MAXIMUM_ERRORS = 5;

	private static readonly TimeSpan refreshInterval = TimeSpan.FromMilliseconds(500);

	/// <summary>While it's running, we show recent times, so that we can see them change.</summary>
	private static readonly TimeSpan window = TimeSpan.FromSeconds(30);

	/// <summary>Keeps the tables up to date until we're told to stop.</summary>
	public async Task ShowAsync(CancellationToken cancel) {
		// If the output's going to a file, there's nothing to keep up to date.
		if (console.Profile.Capabilities.Interactive) {
			await console.Live(Text.Empty).AutoClear(true).StartAsync(async live => {
				while (!cancel.IsCancellationRequested) {
					var snapshot = statistics.TakeSnapshot(window);
					live.UpdateTarget(Render(snapshot, "from the last 30 seconds", RenderWorstError));
					await DelayAsync(refreshInterval, cancel);
				}
			});
		} else {
			await DelayAsync(Timeout.InfiniteTimeSpan, cancel);
		}
	}

	/// <summary>Waits, but comes back early, without an exception, if we're told to stop.</summary>
	private static async Task DelayAsync(TimeSpan delay, CancellationToken cancel)
		=> await Task.Delay(delay, cancel).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

	public void ShowSummary()
		=> console.Write(Render(statistics.TakeSnapshot(), "for the whole run", RenderErrors));

	private IRenderable Render(
		Snapshot snapshot,
		string period,
		Func<Snapshot, IRenderable> errors
	) {
		var sections = new List<IRenderable> {
			new Markup($"[bold]{settings.Users} customers[/] at [blue]{settings.Url}[/] for"
				+ $" {snapshot.Elapsed:h\\:mm\\:ss}. {snapshot.Visits:N0} visits finished."
				+ $" Times are {period}."),
			RenderSteps(snapshot),
			new Columns(RenderWaits(snapshot), RenderQuotes(snapshot), RenderOutcomes(snapshot)) {
				Expand = false
			}
		};
		if (snapshot.Errors.Count > 0) sections.Add(errors(snapshot));
		return new Rows(sections);
	}

	private static Table RenderSteps(Snapshot snapshot) {
		var table = MakeTable("Page", "Here now", "Requests", "Errors", "Typical", "Slow");
		foreach (var step in snapshot.Steps) table.AddRow(
			Describe(step.Step),
			$"{step.Customers:N0}",
			$"{step.Requests:N0}",
			Bad(step.Errors),
			Seconds(step.Times?.Typical),
			Seconds(step.Times?.Slow)
		);
		return table;
	}

	private static Table RenderWaits(Snapshot snapshot) {
		var table = MakeTable("Waiting for", "Typical", "Slow");
		foreach (var wait in snapshot.Waits) table.AddRow(
			Describe(wait.Wait),
			Seconds(wait.Times?.Typical),
			Seconds(wait.Times?.Slow)
		);
		return table;
	}

	private static Table RenderQuotes(Snapshot snapshot) {
		var table = MakeTable("Insurer", "Quotes", "Declined", "Too late", "Failed");
		foreach (var insurer in snapshot.Quotes.Keys.Select(key => key.Insurer).Distinct().Order()) {
			table.AddRow(
				insurer.EscapeMarkup(),
				$"{Count(QuoteResult.Quoted):N0}",
				$"{Count(QuoteResult.Declined):N0}",
				Bad(Count(QuoteResult.TooLate)),
				Bad(Count(QuoteResult.Failed))
			);
			int Count(QuoteResult result) => snapshot.Quotes.GetValueOrDefault((insurer, result));
		}
		return table;
	}

	private static Table RenderOutcomes(Snapshot snapshot) {
		var table = MakeTable("Visits ended with", "");
		foreach (var outcome in Enum.GetValues<Outcome>()) {
			var count = snapshot.Outcomes.GetValueOrDefault(outcome);
			var bad = outcome is Outcome.Refunded or Outcome.GaveUpWaiting or Outcome.Failed;
			table.AddRow(Describe(outcome), bad ? Bad(count) : $"{count:N0}");
		}
		return table;
	}

	/// <summary>Just one line, so that everything fits in a small window while it's running.</summary>
	private static Markup RenderWorstError(Snapshot snapshot) {
		var (message, count) = snapshot.Errors[0];
		return new($"Most common error: [red]{message.EscapeMarkup()}[/] ({count:N0})");
	}

	private static Table RenderErrors(Snapshot snapshot) {
		var table = MakeTable("Why visits failed", "");
		foreach (var (message, count) in snapshot.Errors.Take(MAXIMUM_ERRORS))
			table.AddRow(message.EscapeMarkup(), Bad(count));
		return table;
	}

	private static Table MakeTable(params string[] headings) {
		var table = new Table().Border(TableBorder.Simple);
		table.AddColumn($"[bold]{headings[0]}[/]");
		foreach (var heading in headings.Skip(1))
			table.AddColumn($"[bold]{heading}[/]", column => column.RightAligned());
		return table;
	}

	private static string Bad(int count) => count == 0 ? "0" : $"[red]{count:N0}[/]";

	private static string Seconds(TimeSpan? time)
		=> time is null ? "" : $"{time.Value.TotalSeconds:N2}s";

	private static string Describe(Step step) => step switch {
		Step.FindingCar => "Finding your car",
		Step.Car => "Your car",
		Step.Value => "Your car's value",
		Step.Driver => "About you",
		Step.Cover => "Your cover",
		Step.Quotes => "Your quotes",
		Step.Policy => "Your policy",
		_ => step.ToString()
	};

	private static string Describe(Wait wait) => wait switch {
		Wait.Car => "The car",
		Wait.Quotes => "All the quotes",
		_ => "The policy"
	};

	private static string Describe(Outcome outcome) => outcome switch {
		Outcome.Insured => "A policy",
		Outcome.Refunded => "A refund",
		Outcome.Cancelled => "A cancelled payment",
		Outcome.DidNotBuy => "Quotes, but no sale",
		Outcome.NoQuotes => "No quotes",
		Outcome.Left => "Leaving early",
		Outcome.GaveUpWaiting => "Giving up waiting",
		_ => "An error"
	};
}