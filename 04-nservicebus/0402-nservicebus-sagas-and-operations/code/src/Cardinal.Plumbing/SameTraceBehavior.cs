using NServiceBus.Pipeline;

namespace Cardinal.Plumbing;

/// <summary>
/// Everybody who receives an event starts a new trace, unless we say not to. We want to see the
/// whole of a customer's request in one place.
/// </summary>
internal class SameTraceBehavior : Behavior<IOutgoingPhysicalMessageContext> {
	public override Task Invoke(IOutgoingPhysicalMessageContext context, Func<Task> next) {
		var isEvent = context.Headers.GetValueOrDefault(Headers.MessageIntent) == "Publish";
		if (isEvent) context.Headers.Remove(Headers.StartNewTrace);
		return next();
	}
}