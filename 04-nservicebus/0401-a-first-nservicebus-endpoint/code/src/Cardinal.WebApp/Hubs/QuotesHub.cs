using Microsoft.AspNetCore.SignalR;

namespace Cardinal.WebApp.Hubs;

/// <summary>Tells browsers when there's something new to see.</summary>
public class QuotesHub : Hub {
	/// <summary>A browser calls this to say which customer's page it's showing.</summary>
	public Task Watch(Guid quoteRequestId)
		=> Groups.AddToGroupAsync(Context.ConnectionId, quoteRequestId.ToString());
}