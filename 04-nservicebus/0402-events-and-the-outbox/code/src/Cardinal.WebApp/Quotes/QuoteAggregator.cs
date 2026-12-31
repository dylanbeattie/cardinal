using System.Text;
using Cardinal.Messages;
using Cardinal.Plumbing;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Telemetry;
using Microsoft.EntityFrameworkCore;

namespace Cardinal.WebApp.Quotes;

/// <summary>Collects the insurers' answers, and decides when we've waited long enough.</summary>
public class QuoteAggregator(
	CardinalDbContext db,
	IMessageBus bus,
	IConfiguration configuration,
	BusinessMetrics metrics
) {
	public async Task AddAsync(
		Guid roundId,
		string insurer,
		Action<Quote> update,
		CancellationToken cancel
	) {
		// Two insurers can answer at the same moment. If neither can see the other's answer, neither
		// of them is the last one, and we wait until the deadline.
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
		if (answers >= round.InsurersAsked.Count) await CompleteAsync(roundId, cancel);

		await bus.PublishAsync(new QuotesChanged(round.QuoteRequestId), cancel);
		await db.SaveChangesAsync(cancel);
	}

	/// <summary>
	/// Completes every round that's past its deadline, whether or not all the insurers have answered.
	/// </summary>
	public async Task CompleteOverdueRoundsAsync(CancellationToken cancel) {
		var overdue = await db.QuoteRounds
			.Where(round => round.CompletedAt == null && round.Deadline < DateTime.UtcNow)
			.Select(round => new { round.Id, round.QuoteRequestId })
			.ToListAsync(cancel);
		foreach (var round in overdue) {
			await using var transaction = await db.Database.BeginTransactionAsync(cancel);
			await CompleteAsync(round.Id, cancel);
			await bus.PublishAsync(new QuotesChanged(round.QuoteRequestId), cancel);
			await db.SaveChangesAsync(cancel);
			await transaction.CommitAsync(cancel);
		}
	}

	private async Task CompleteAsync(Guid roundId, CancellationToken cancel) {
		// Two answers can arrive at the same moment, or one just as we reach the deadline. Only one of
		// them changes this row.
		var changed = await db.QuoteRounds
			.Where(round => round.Id == roundId && round.CompletedAt == null)
			.ExecuteUpdateAsync(round => round.SetProperty(r => r.CompletedAt, DateTime.UtcNow), cancel);
		if (changed == 0) return;

		var quoteRequest = await db.QuoteRequests
			.AsNoTracking()
			.SingleAsync(quoteRequest => quoteRequest.Rounds.Any(round => round.Id == roundId), cancel);
		var quotes = await db.Quotes
			.AsNoTracking()
			.Where(quote => quote.QuoteRoundId == roundId)
			.ToListAsync(cancel);
		await bus.SendAsync(
			new SendEmail(
				quoteRequest.EmailAddress!,
				"Your car insurance quotes",
				WriteEmail(quoteRequest, quotes)
			),
			cancel
		);
	}

	private string WriteEmail(QuoteRequest quoteRequest, List<Quote> quotes) {
		var body = new StringBuilder();
		body.AppendLine($"Dear {quoteRequest.Title} {quoteRequest.LastName},");
		body.AppendLine();
		if (quotes.All(quote => quote.AnnualPremium is null)) {
			body.AppendLine("We're sorry, but we couldn't get you a quote for your"
				+ $" {quoteRequest.Make} {quoteRequest.Model}, {quoteRequest.Registration}.");
			body.AppendLine();
			body.AppendLine("To change your cover and try again,"
				+ $" visit {configuration["PublicUrl"]}/quote/{quoteRequest.Id}/cover");
			return body.ToString();
		}

		body.AppendLine($"Here are your quotes to insure your {quoteRequest.Make}"
			+ $" {quoteRequest.Model}, {quoteRequest.Registration}:");
		body.AppendLine();
		foreach (var quote in quotes.OrderBy(quote => quote.AnnualPremium ?? Decimal.MaxValue)) {
			body.AppendLine(quote.Status switch {
				QuoteStatus.Quoted => $"* {quote.Insurer}: £{quote.AnnualPremium:N2} a year",
				QuoteStatus.Declined => $"* {quote.Insurer}: no quote. {quote.DeclineReason}",
				_ => $"* {quote.Insurer}: didn't answer"
			});
		}
		body.AppendLine();
		body.AppendLine("To buy one of these policies,"
			+ $" visit {configuration["PublicUrl"]}/quote/{quoteRequest.Id}/quotes");
		return body.ToString();
	}
}