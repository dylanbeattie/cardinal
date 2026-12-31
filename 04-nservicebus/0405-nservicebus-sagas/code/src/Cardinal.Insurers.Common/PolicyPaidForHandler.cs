using Cardinal.Messages;
using Microsoft.Extensions.Logging;

namespace Cardinal.Insurers.Common;

public class PolicyPaidForHandler(
	IInsurer insurer,
	ILogger<PolicyPaidForHandler> logger
) : IHandleMessages<PolicyPaidFor> {
	public async Task Handle(PolicyPaidFor message, IMessageHandlerContext context) {
		// Every insurer's service hears about every policy. This one might not be ours.
		if (message.Insurer != insurer.Name) return;

		// We've been switched off, or somebody's retried a message from last week.
		if (message.ActivateBefore < DateTimeOffset.UtcNow) {
			logger.LogWarning("Too late to activate quote {Quote}.", message.QuoteReference);
			return;
		}

		using var cancel = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken);
		cancel.CancelAfter(TimeSpan.FromSeconds(8));
		var policyNumber = await insurer.ActivateAsync(message, cancel.Token);
		await context.Publish(new PolicyActivated(message.PurchaseId, policyNumber));
	}
}