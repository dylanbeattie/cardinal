using Cardinal.Messages;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Quotes;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;

namespace Cardinal.Tests.Quotes;

public sealed class QuoteAggregatorTests : IDisposable {
	private readonly CardinalApp app = new();

	[Fact]
	public async Task When_every_insurer_has_answered_we_send_one_email_with_the_cheapest_first() {
		var round = app.SaveRound();

		await app.Receive(new QuoteReceived(round.Id, "Aardvark", "AQ-1", 207.52m, 250));
		await app.Receive(new QuoteDeclined(round.Id, "Capybara", "Too young."));
		app.Bus.Emails.ShouldBeEmpty();
		await app.Receive(new QuoteReceived(round.Id, "Bullfrog", "BF1", 161.19m, 300));

		var (to, _, body) = app.Bus.Emails.ShouldHaveSingleItem();
		to.ShouldBe("alex@example.com");
		body.ShouldContain($"/quote/{round.QuoteRequestId}/quotes");
		body.ShouldContain("Capybara: no quote. Too young.");
		body.IndexOf("Bullfrog: £161.19", StringComparison.Ordinal)
			.ShouldBeInRange(0, body.IndexOf("Aardvark: £207.52", StringComparison.Ordinal));
		app.QuotesFor(round.QuoteRequestId).Count.ShouldBe(3);
	}

	[Fact]
	public async Task If_every_answer_arrives_at_once_the_customer_still_gets_one_email() {
		var round = app.SaveRound();

		await Task.WhenAll(
			app.Receive(new QuoteReceived(round.Id, "Aardvark", "AQ-1", 207.52m, 250)),
			app.Receive(new QuoteReceived(round.Id, "Bullfrog", "BF1", 161.19m, 300)),
			app.Receive(new QuoteDeclined(round.Id, "Capybara", "Too young."))
		);

		app.Bus.Emails.ShouldHaveSingleItem();
	}

	[Fact]
	public async Task At_the_deadline_the_customer_gets_what_weve_got() {
		var round = app.SaveRound(round => round.Deadline = DateTime.UtcNow.AddSeconds(-1));
		await app.Receive(new QuoteReceived(round.Id, "Aardvark", "AQ-1", 207.52m, 250));

		await CompleteOverdueRounds();
		await CompleteOverdueRounds();

		app.Bus.Emails.ShouldHaveSingleItem().Body.ShouldContain("Aardvark: £207.52");
	}

	[Fact]
	public async Task Before_the_deadline_we_keep_waiting() {
		app.SaveRound();

		await CompleteOverdueRounds();

		app.Bus.Emails.ShouldBeEmpty();
	}

	[Fact]
	public async Task A_late_quote_is_saved_but_does_not_send_another_email() {
		var round = app.SaveRound(round => round.CompletedAt = DateTime.UtcNow);

		foreach (var insurer in new[] { "Aardvark", "Bullfrog", "Capybara" }) {
			await app.Receive(new QuoteReceived(round.Id, insurer, "1", 200, 250));
		}

		app.QuotesFor(round.QuoteRequestId).Count.ShouldBe(3);
		app.Bus.Emails.ShouldBeEmpty();
	}

	[Fact]
	public async Task The_same_insurers_second_answer_is_ignored() {
		var round = app.SaveRound(round => round.InsurersAsked = ["Aardvark", "Bullfrog"]);

		await app.Receive(new QuoteReceived(round.Id, "Aardvark", "AQ-1", 207.52m, 250));
		await app.Receive(new QuoteReceived(round.Id, "Aardvark", "AQ-2", 207.52m, 250));

		app.QuotesFor(round.QuoteRequestId).ShouldHaveSingleItem().Reference.ShouldBe("AQ-1");
		app.Bus.Emails.ShouldBeEmpty();
	}

	[Fact]
	public async Task If_nobody_has_a_quote_the_email_says_so() {
		var round = app.SaveRound(round => round.InsurersAsked = ["Aardvark"]);

		await app.Receive(new QuoteFailed(round.Id, "Aardvark"));

		app.Bus.Emails.ShouldHaveSingleItem().Body.ShouldContain("couldn't get you a quote");
	}

	[Fact]
	public async Task A_browser_thats_watching_hears_about_it() {
		var cancel = TestContext.Current.CancellationToken;
		var round = app.SaveRound();
		await using var browser = new HubConnectionBuilder()
			.WithUrl("https://localhost/hubs/quotes", options => {
				options.HttpMessageHandlerFactory = _ => app.Server.CreateHandler();
				options.Transports = Microsoft.AspNetCore.Http.Connections.HttpTransportType.LongPolling;
			})
			.Build();
		var changed = new TaskCompletionSource();
		browser.On("QuotesChanged", changed.SetResult);
		await browser.StartAsync(cancel);
		await browser.InvokeAsync("Watch", round.QuoteRequestId, cancel);

		await app.Receive(new QuotesChanged(round.QuoteRequestId));

		await changed.Task.WaitAsync(TimeSpan.FromSeconds(5), cancel);
	}

	private async Task CompleteOverdueRounds() {
		await using var scope = app.Services.CreateAsyncScope();
		await scope.ServiceProvider
			.GetRequiredService<QuoteAggregator>()
			.CompleteOverdueRoundsAsync(TestContext.Current.CancellationToken);
	}

	public void Dispose() => app.Dispose();
}