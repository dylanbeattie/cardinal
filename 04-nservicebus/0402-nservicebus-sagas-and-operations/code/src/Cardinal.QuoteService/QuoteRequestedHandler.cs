using Cardinal.Messages;

namespace Cardinal.QuoteService;

public class QuoteRequestedHandler(IInsurer insurer) : IHandleMessages<QuoteRequested> {
	private static readonly TimeSpan timeout = TimeSpan.FromSeconds(8);

	public async Task Handle(QuoteRequested request, IMessageHandlerContext context) {
		// Getting a quote can take several requests, so HttpClient's own timeout isn't enough.
		using var cancel = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken);
		cancel.CancelAfter(timeout);
		var quote = await insurer.GetQuoteAsync(request, cancel.Token);

		if (quote.AnnualPremium is null) {
			await context.Reply(
				new QuoteDeclined(request.RoundId, insurer.Name, quote.DeclineReason ?? "No reason given.")
			);
			return;
		}
		await context.Reply(new QuoteReceived(
			request.RoundId,
			insurer.Name,
			quote.Reference,
			quote.AnnualPremium.Value,
			quote.Excess ?? 0
		));
	}
}