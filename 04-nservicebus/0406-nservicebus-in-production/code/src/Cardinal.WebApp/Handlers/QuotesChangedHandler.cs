using Cardinal.Messages;
using Cardinal.WebApp.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace Cardinal.WebApp.Handlers;

/// <summary>Tells any browser that's watching.</summary>
public class QuotesChangedHandler(IHubContext<QuotesHub> hub) : IHandleMessages<QuotesChanged> {
	public Task Handle(QuotesChanged message, IMessageHandlerContext context)
		=> hub.Clients
			.Group(message.QuoteRequestId.ToString())
			.SendAsync("QuotesChanged", context.CancellationToken);
}