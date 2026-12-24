using Cardinal.Messages;
using Cardinal.Plumbing;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Quotes;

namespace Cardinal.WebApp.Handlers;

/// <summary>Gives each insurer's answer to the aggregator.</summary>
public class QuoteHandler(QuoteAggregator aggregator)
	: IMessageHandler<QuoteReceived>, IMessageHandler<QuoteDeclined>, IMessageHandler<QuoteFailed> {

	public Task HandleAsync(QuoteReceived message, CancellationToken cancel)
		=> aggregator.AddAsync(message.RoundId, message.Insurer, quote => {
			quote.Status = QuoteStatus.Quoted;
			quote.Reference = message.Reference;
			quote.AnnualPremium = message.AnnualPremium;
			quote.Excess = message.Excess;
		}, cancel);

	public Task HandleAsync(QuoteDeclined message, CancellationToken cancel)
		=> aggregator.AddAsync(message.RoundId, message.Insurer, quote => {
			quote.Status = QuoteStatus.Declined;
			quote.DeclineReason = message.Reason;
		}, cancel);

	public Task HandleAsync(QuoteFailed message, CancellationToken cancel)
		=> aggregator.AddAsync(
			message.RoundId,
			message.Insurer,
			quote => quote.Status = QuoteStatus.Failed,
			cancel
		);
}