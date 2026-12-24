using Microsoft.AspNetCore.Mvc.Filters;
using NServiceBus.TransactionalSession;

namespace Cardinal.WebApp.Messaging;

/// <summary>
/// Saves this action's changes and sends its messages, or, if anything goes wrong, does neither.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public class SendsMessagesAttribute : Attribute, IAsyncResourceFilter {
	public async Task OnResourceExecutionAsync(
		ResourceExecutingContext context,
		ResourceExecutionDelegate next
	) {
		var cancel = context.HttpContext.RequestAborted;
		var session = context.HttpContext.RequestServices.GetRequiredService<ITransactionalSession>();
		var options = new SqlPersistenceOpenSessionOptions {
			// The default is two seconds, and customers are waiting.
			CommitDelayIncrement = TimeSpan.FromMilliseconds(500)
		};
		await session.Open(options, cancel);
		var result = await next();
		if (result.Exception is null) await session.Commit(cancel);
	}
}