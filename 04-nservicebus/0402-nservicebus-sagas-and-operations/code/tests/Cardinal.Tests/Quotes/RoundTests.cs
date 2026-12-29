using Cardinal.Messages;
using Cardinal.WebApp.Quotes;
using Microsoft.AspNetCore.SignalR.Client;

namespace Cardinal.Tests.Quotes;

/// <summary>What the customer sees while the saga decides.</summary>
public sealed class RoundTests : IDisposable {
	private readonly CardinalApp app = new();

	[Fact]
	public async Task The_email_has_every_answer_with_the_cheapest_first() {
		var round = app.SaveRound();
		await app.Receive(new QuoteReceived(round.Id, "Aardvark", "AQ-1", 207.52m, 250));
		await app.Receive(new QuoteDeclined(round.Id, "Capybara", "Too young."));
		await app.Receive(new QuoteReceived(round.Id, "Bullfrog", "BF1", 161.19m, 300));
		app.Bus.Emails.ShouldBeEmpty();

		await app.Receive(new CompleteRound(round.Id));

		var (to, _, body) = app.Bus.Emails.ShouldHaveSingleItem();
		to.ShouldBe("alex@example.com");
		body.ShouldContain($"/quote/{round.QuoteRequestId}/quotes");
		body.ShouldContain("Capybara: no quote. Too young.");
		body.ShouldNotContain("in time");
		body.IndexOf("Bullfrog: £161.19", StringComparison.Ordinal)
			.ShouldBeInRange(0, body.IndexOf("Aardvark: £207.52", StringComparison.Ordinal));
	}

	[Fact]
	public async Task The_email_says_if_somebody_didnt_answer() {
		var round = app.SaveRound();
		await app.Receive(new QuoteReceived(round.Id, "Aardvark", "AQ-1", 207.52m, 250));

		await app.Receive(new CompleteRound(round.Id));

		app.Bus.Emails.ShouldHaveSingleItem().Body
			.ShouldContain("2 of our 3 insurers didn't answer in time");
	}

	[Fact]
	public async Task If_nobody_has_a_quote_the_email_says_so() {
		var round = app.SaveRound();

		await app.Receive(new CompleteRound(round.Id));

		app.Bus.Emails.ShouldHaveSingleItem().Body.ShouldContain("couldn't get you a quote");
	}

	[Fact]
	public async Task A_late_quote_is_saved_but_does_not_send_another_email() {
		var round = app.SaveRound(round => round.CompletedAt = DateTime.UtcNow);

		await app.Receive(new QuoteReceived(round.Id, "Aardvark", "AQ-1", 207.52m, 250));

		app.QuotesFor(round.QuoteRequestId).ShouldHaveSingleItem();
		app.Bus.Emails.ShouldBeEmpty();
	}

	[Fact]
	public async Task The_same_insurers_second_answer_is_ignored() {
		var round = app.SaveRound();

		await app.Receive(new QuoteReceived(round.Id, "Aardvark", "AQ-1", 207.52m, 250));
		await app.Receive(new QuoteReceived(round.Id, "Aardvark", "AQ-2", 207.52m, 250));

		app.QuotesFor(round.QuoteRequestId).ShouldHaveSingleItem().Reference.ShouldBe("AQ-1");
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

	public void Dispose() => app.Dispose();
}