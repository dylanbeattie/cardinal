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
			await session.Open(new SqlPersistenceOpenSessionOptions {
				// The default is two seconds, and customers are waiting.
				CommitDelayIncrement = TimeSpan.FromMilliseconds(500)
			});
			var result = await next();
			if (result.Exception is null) await session.Commit();
		}
	}
}