using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using NServiceBus.TransactionalSession;

namespace Cardinal.WebApp.Messaging;

/// <summary>
/// Saves this action's changes and sends its messages, or, if anything goes wrong, does neither.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class RequiresTransactionalSessionAttribute()
	: TypeFilterAttribute(typeof(TransactionalSessionFilter)) {

	private class TransactionalSessionFilter(ITransactionalSession session) : IAsyncResourceFilter {
		public async Task OnResourceExecutionAsync(
			ResourceExecutingContext context,
			ResourceExecutionDelegate next
		) {
			await session.OpenAsync(context.HttpContext.RequestAborted);
			var result = await next();
			if (result.Exception is null) await session.Commit();
		}
	}
}