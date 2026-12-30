using System.Text;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Email;
using Cardinal.WebApp.Hubs;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Cardinal.WebApp.Quotes;

/// <summary>Collects the insurers' answers, and decides when we've waited long enough.</summary>
public class QuoteAggregator(
	CardinalDbContext db,
	IMailSender mail,
	IHubContext<QuotesHub> hub,
	IConfiguration configuration
) {
	public async Task AddAsync(
		Guid roundId,
		string insurer,
		Action<Quote> update,
		CancellationToken cancel
	) {
		var round = await db.QuoteRounds.FindAsync([roundId], cancel);
		if (round is null) return;

		var quote = new Quote {
			QuoteRequestId = round.QuoteRequestId,
			QuoteRoundId = roundId,
			Insurer = insurer
		};
		update(quote);
		db.Quotes.Add(quote);
		await db.SaveChangesAsync(cancel);

		var answers = await db.Quotes.CountAsync(quote => quote.QuoteRoundId == roundId, cancel);
		if (answers >= round.InsurersAsked.Count) await CompleteAsync(roundId, cancel);

		await hub.Clients.Group(round.QuoteRequestId.ToString()).SendAsync("QuotesChanged", cancel);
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
			await CompleteAsync(round.Id, cancel);
			await hub.Clients.Group(round.QuoteRequestId.ToString()).SendAsync("QuotesChanged", cancel);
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
		mail.Send(
			quoteRequest.EmailAddress!,
			"Your car insurance quotes",
			WriteEmail(quoteRequest, quotes)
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