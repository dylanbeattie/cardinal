using System.Text;
using Cardinal.Messages;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Telemetry;
using Microsoft.EntityFrameworkCore;

namespace Cardinal.WebApp.Quotes;

/// <summary>Collects the insurers' answers, and decides when we've waited long enough.</summary>
public class QuoteAggregator(
	CardinalDbContext db,
	IConfiguration configuration,
	BusinessMetrics metrics
) {
	public async Task AddAsync(
		Guid roundId,
		string insurer,
		Action<Quote> update,
		IMessageHandlerContext context
	) {
		var cancel = context.CancellationToken;
		// Two insurers can answer at the same moment. If neither can see the other's answer, neither
		// of them is the last one, and we wait for ever.
		var round = await db.LockRoundAsync(roundId, cancel);
		if (round is null) return;

		// The same answer, in a different message. That happens if a quote service handles the same
		// request twice.
		var alreadySaved = await db.Quotes.AnyAsync(
			quote => quote.QuoteRoundId == roundId && quote.Insurer == insurer,
			cancel
		);
		if (alreadySaved) return;

		var quote = new Quote {
			QuoteRequestId = round.QuoteRequestId,
			QuoteRoundId = roundId,
			Insurer = insurer
		};
		update(quote);
		db.Quotes.Add(quote);
		await db.SaveChangesAsync(cancel);
		metrics.InsurerAnswered(insurer, quote.Status, DateTime.UtcNow - round.StartedAt);

		var answers = await db.Quotes.CountAsync(quote => quote.QuoteRoundId == roundId, cancel);
		if (answers >= round.InsurersAsked.Count) await CompleteAsync(round, context);

		await context.Publish(new QuotesChanged(round.QuoteRequestId));
		await db.SaveChangesAsync(cancel);
	}

	/// <summary>Completes a round, whether or not all the insurers have answered.</summary>
	public async Task StopWaitingAsync(Guid roundId, IMessageHandlerContext context) {
		var round = await db.LockRoundAsync(roundId, context.CancellationToken);
		if (round is null or { CompletedAt: not null }) return;
		await CompleteAsync(round, context);
		await context.Publish(new QuotesChanged(round.QuoteRequestId));
		await db.SaveChangesAsync(context.CancellationToken);
	}

	private async Task CompleteAsync(QuoteRound round, IMessageHandlerContext context) {
		if (round.CompletedAt is not null) return;
		round.CompletedAt = DateTime.UtcNow;

		var request = await db.QuoteRequests.FindAsync(
			[round.QuoteRequestId],
			context.CancellationToken
		);
		await db.Quotes
			.Where(quote => quote.QuoteRoundId == round.Id)
			.LoadAsync(context.CancellationToken);
		await context.Send(new SendEmail(
			request!.EmailAddress!,
			"Your car insurance quotes",
			WriteEmail(request, round)
		));
	}

	private string WriteEmail(QuoteRequest request, QuoteRound round) {
		var quotes = round.Quotes;
		var body = new StringBuilder();
		body.AppendLine($"Dear {request.Title} {request.LastName},");
		body.AppendLine();
		if (quotes.All(quote => quote.AnnualPremium is null)) {
			body.AppendLine("We're sorry, but we couldn't get you a quote for your"
				+ $" {request.Make} {request.Model}, {request.Registration}.");
			body.AppendLine();
			body.AppendLine("To change your cover and try again,"
				+ $" visit {configuration["PublicUrl"]}/quote/{request.Id}/cover");
			return body.ToString();
		}

		body.AppendLine(
			$"Here are your quotes to insure your {request.Make} {request.Model}, {request.Registration}:"
		);
		body.AppendLine();
		foreach (var quote in quotes.OrderBy(quote => quote.AnnualPremium ?? Decimal.MaxValue)) {
			body.AppendLine(quote.Status switch {
				QuoteStatus.Quoted => $"* {quote.Insurer}: £{quote.AnnualPremium:N2} a year",
				_ => $"* {quote.Insurer}: no quote. {quote.DeclineReason}"
			});
		}
		if (round.NeverAnswered > 0) {
			body.AppendLine($"* {round.NeverAnswered} of our {round.InsurersAsked.Count} insurers didn't"
				+ " answer in time");
		}
		body.AppendLine();
		body.AppendLine("To buy one of these policies,"
			+ $" visit {configuration["PublicUrl"]}/quote/{request.Id}/quotes");
		return body.ToString();
	}
}