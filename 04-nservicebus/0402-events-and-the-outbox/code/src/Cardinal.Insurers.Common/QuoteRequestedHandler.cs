using Cardinal.Messages;
using Cardinal.Plumbing;

namespace Cardinal.Insurers.Common;

public class QuoteRequestedHandler(
	IInsurer insurer,
	IMessageBus bus,
	Retry retry,
	CircuitBreaker breaker
) : IMessageHandler<QuoteRequested> {
	public async Task HandleAsync(QuoteRequested message, CancellationToken cancel) {
		InsurerQuote quote;
		try {
			quote = await breaker.RunAsync(()
				=> retry.RunAsync(
					$"get a quote from {insurer.Name}",
					token => insurer.GetQuoteAsync(message, token),
					cancel
				));
		} catch (Exception) when (!cancel.IsCancellationRequested) {
			await bus.PublishAsync(new QuoteFailed(message.RoundId, insurer.Name), cancel);
			return;
		}

		if (quote.AnnualPremium is null) {
			await bus.PublishAsync(
				new QuoteDeclined(message.RoundId, insurer.Name, quote.DeclineReason ?? "No reason given."),
				cancel
			);
			return;
		}
		await bus.PublishAsync(
			new QuoteReceived(
				message.RoundId,
				insurer.Name,
				quote.Reference,
				quote.AnnualPremium.Value,
				quote.Excess ?? 0
			),
			cancel
		);
	}
}