using Cardinal.Messages;
using Cardinal.Plumbing;

namespace Cardinal.Insurers.Common;

public class QuoteRequestedHandler(
	IInsurer insurer,
	CircuitBreaker breaker
) : IHandleMessages<QuoteRequested> {
	private static readonly TimeSpan timeout = TimeSpan.FromSeconds(8);

	public async Task Handle(QuoteRequested message, IMessageHandlerContext context) {
		InsurerQuote quote;
		try {
			// Getting a quote can take several requests, so HttpClient's own timeout isn't enough.
			using var cancel = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken);
			cancel.CancelAfter(timeout);
			quote = await breaker.RunAsync(() => insurer.GetQuoteAsync(message, cancel.Token));
		} catch (Exception exception) when (exception is CircuitOpenException || context.IsLastTry) {
			await context.Publish(new QuoteFailed(message.RoundId, insurer.Name));
			return;
		}

		if (quote.AnnualPremium is null) {
			await context.Publish(
				new QuoteDeclined(message.RoundId, insurer.Name, quote.DeclineReason ?? "No reason given.")
			);
			return;
		}
		await context.Publish(new QuoteReceived(
			message.RoundId,
			insurer.Name,
			quote.Reference,
			quote.AnnualPremium.Value,
			quote.Excess ?? 0
		));
	}
}