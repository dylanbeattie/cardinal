using System.Text;
using Cardinal.Messages;
using Cardinal.WebApp.Data;
using Microsoft.EntityFrameworkCore;

namespace Cardinal.WebApp.Quotes;

/// <summary>Sends the customer an email with all of their quotes.</summary>
public class CompleteRoundHandler(
	CardinalDbContext db,
	IConfiguration configuration
) : IHandleMessages<CompleteRound> {
	public async Task Handle(CompleteRound message, IMessageHandlerContext context) {
		var round = await db.QuoteRounds
			.Include(round => round.QuoteRequest)
			.Include(round => round.Quotes)
			.SingleAsync(round => round.Id == message.RoundId, context.CancellationToken);
		round.CompletedAt = DateTime.UtcNow;

		var quoteRequest = round.QuoteRequest!;
		await context.Send(new SendEmail(
			quoteRequest.EmailAddress!,
			"Your car insurance quotes",
			WriteEmail(quoteRequest, round)
		));
		await context.Publish(new QuotesChanged(quoteRequest.Id));
		await db.SaveChangesAsync(context.CancellationToken);
	}

	private string WriteEmail(QuoteRequest quoteRequest, QuoteRound round) {
		var quotes = round.Quotes;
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
				_ => $"* {quote.Insurer}: no quote. {quote.DeclineReason}"
			});
		}
		if (round.NeverAnswered > 0) {
			body.AppendLine($"* {round.NeverAnswered} of our {round.InsurersAsked.Count} insurers didn't"
				+ " answer in time");
		}
		body.AppendLine();
		body.AppendLine("To buy one of these policies,"
			+ $" visit {configuration["PublicUrl"]}/quote/{quoteRequest.Id}/quotes");
		return body.ToString();
	}
}