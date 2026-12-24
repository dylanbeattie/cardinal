using Cardinal.Messages;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Telemetry;
using Microsoft.EntityFrameworkCore;

namespace Cardinal.WebApp.Quotes;

/// <summary>Saves each insurer's answer, so that the customer can see it.</summary>
public class SaveQuoteHandler(CardinalDbContext db, BusinessMetrics metrics)
	: IHandleMessages<QuoteReceived>, IHandleMessages<QuoteDeclined> {

	public Task Handle(QuoteReceived message, IMessageHandlerContext context)
		=> SaveAsync(message.RoundId, message.Insurer, quote => {
			quote.Status = QuoteStatus.Quoted;
			quote.Reference = message.Reference;
			quote.AnnualPremium = message.AnnualPremium;
			quote.Excess = message.Excess;
		}, context);

	public Task Handle(QuoteDeclined message, IMessageHandlerContext context)
		=> SaveAsync(message.RoundId, message.Insurer, quote => {
			quote.Status = QuoteStatus.Declined;
			quote.DeclineReason = message.Reason;
		}, context);

	private async Task SaveAsync(
		Guid roundId,
		string insurer,
		Action<Quote> update,
		IMessageHandlerContext context
	) {
		var cancel = context.CancellationToken;
		var round = await db.QuoteRounds
			.Include(round => round.Quotes)
			.SingleOrDefaultAsync(round => round.Id == roundId, cancel);
		// The same answer, in a different message. That happens if a quote service handles the same
		// request twice.
		if (round is null || round.Quotes.Any(quote => quote.Insurer == insurer)) return;

		var quote = new Quote {
			QuoteRequestId = round.QuoteRequestId,
			QuoteRoundId = roundId,
			Insurer = insurer
		};
		update(quote);
		db.Quotes.Add(quote);
		await context.Publish(new QuotesChanged(round.QuoteRequestId));
		await db.SaveChangesAsync(cancel);
		metrics.InsurerAnswered(insurer, quote.Status, DateTime.UtcNow - round.StartedAt);
	}
}