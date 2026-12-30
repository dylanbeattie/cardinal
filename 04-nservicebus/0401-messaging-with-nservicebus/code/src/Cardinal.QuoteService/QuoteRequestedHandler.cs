using Cardinal.Messages;
using Cardinal.Plumbing;

namespace Cardinal.QuoteService;

public class QuoteRequestedHandler(
	IInsurer insurer,
	CircuitBreaker breaker
) : IHandleMessages<QuoteRequested> {
	private static readonly TimeSpan timeout = TimeSpan.FromSeconds(8);

	public async Task Handle(QuoteRequested request, IMessageHandlerContext context) {
		InsurerQuote quote;
		try {
			// Getting a quote can take several requests, so HttpClient's own timeout isn't enough.
			using var cancel = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken);
			cancel.CancelAfter(timeout);
			quote = await breaker.RunAsync(() => insurer.GetQuoteAsync(request, cancel.Token));
		} catch (Exception exception) when (exception is CircuitOpenException || context.IsLastTry) {
			await context.Publish(new QuoteFailed(request.RoundId, insurer.Name));
			return;
		}

		if (quote.AnnualPremium is null) {
			await context.Publish(
				new QuoteDeclined(request.RoundId, insurer.Name, quote.DeclineReason ?? "No reason given.")
			);
			return;
		}
		await context.Publish(new QuoteReceived(
			request.RoundId,
			insurer.Name,
			quote.Reference,
			quote.AnnualPremium.Value,
			quote.Excess ?? 0
		));
	}
}