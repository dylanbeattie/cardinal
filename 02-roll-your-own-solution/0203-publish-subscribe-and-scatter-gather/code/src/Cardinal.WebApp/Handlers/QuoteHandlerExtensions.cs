using Cardinal.Messages;
using Cardinal.Plumbing;

namespace Cardinal.WebApp.Handlers;

public static class QuoteHandlerExtensions {
	extension(IServiceCollection services) {
		public IServiceCollection AddQuoteMessageHandlers()
			=> services
				.AddMessageHandler<QuoteReceived, QuoteHandler>()
				.AddMessageHandler<QuoteDeclined, QuoteHandler>()
				.AddMessageHandler<QuoteFailed, QuoteHandler>();
	}
}