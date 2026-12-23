using Cardinal.Messages;
using Cardinal.Plumbing;
using Cardinal.WebApp.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace Cardinal.WebApp.Handlers;

/// <summary>Tells any browser that's watching.</summary>
public class QuotesChangedHandler(IHubContext<QuotesHub> hub) : IMessageHandler<QuotesChanged> {
	public Task HandleAsync(QuotesChanged message, CancellationToken cancel)
		=> hub.Clients.Group(message.QuoteRequestId.ToString()).SendAsync("QuotesChanged", cancel);
}