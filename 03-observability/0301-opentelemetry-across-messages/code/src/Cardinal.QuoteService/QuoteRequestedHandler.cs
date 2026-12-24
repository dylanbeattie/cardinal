using Cardinal.Messages;
using Cardinal.Plumbing;

namespace Cardinal.QuoteService;

public class QuoteRequestedHandler(
	IInsurer insurer,
	IMessageBus bus,
	Retry retry,
	CircuitBreaker breaker
) : IMessageHandler<QuoteRequested> {
	public async Task HandleAsync(QuoteRequested request, CancellationToken stopping) {
		InsurerQuote quote;
		try {
			quote = await breaker.RunAsync(()
				=> retry.RunAsync(
					$"get a quote from {insurer.Name}",
					cancel => insurer.GetQuoteAsync(request, cancel),
					stopping
				));
		} catch (Exception) when (!stopping.IsCancellationRequested) {
			await bus.PublishAsync(new QuoteFailed(request.RoundId, insurer.Name), stopping);
			return;
		}

		if (quote.AnnualPremium is null) {
			await bus.PublishAsync(
				new QuoteDeclined(request.RoundId, insurer.Name, quote.DeclineReason ?? "No reason given."),
				stopping
			);
			return;
		}
		await bus.PublishAsync(
			new QuoteReceived(
				request.RoundId,
				insurer.Name,
				quote.Reference,
				quote.AnnualPremium.Value,
				quote.Excess ?? 0
			),
			stopping
		);
	}
}