using Cardinal.Messages;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Quotes;

namespace Cardinal.WebApp.Handlers;

/// <summary>Gives each insurer's answer to the aggregator.</summary>
public class QuoteHandler(QuoteAggregator aggregator)
	: IHandleMessages<QuoteReceived>,
		IHandleMessages<QuoteDeclined>,
		IHandleMessages<QuoteFailed>,
		IHandleMessages<StopWaitingForQuotes> {

	public Task Handle(QuoteReceived message, IMessageHandlerContext context)
		=> aggregator.AddAsync(message.RoundId, message.Insurer, quote => {
			quote.Status = QuoteStatus.Quoted;
			quote.Reference = message.Reference;
			quote.AnnualPremium = message.AnnualPremium;
			quote.Excess = message.Excess;
		}, context);

	public Task Handle(QuoteDeclined message, IMessageHandlerContext context)
		=> aggregator.AddAsync(message.RoundId, message.Insurer, quote => {
			quote.Status = QuoteStatus.Declined;
			quote.DeclineReason = message.Reason;
		}, context);

	public Task Handle(QuoteFailed message, IMessageHandlerContext context)
		=> aggregator.AddAsync(
			message.RoundId,
			message.Insurer,
			quote => quote.Status = QuoteStatus.Failed,
			context
		);

	public Task Handle(StopWaitingForQuotes message, IMessageHandlerContext context)
		=> aggregator.StopWaitingAsync(message.RoundId, context);
}