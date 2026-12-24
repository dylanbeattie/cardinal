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
		await session.OpenAsync(cancel);
		var result = await next();
		if (result.Exception is null) await session.Commit(cancel);
	}
}