using Cardinal.Messages;

namespace Cardinal.QuoteService;

public class PolicyPaidForHandler(
	IInsurer insurer,
	ILogger<PolicyPaidForHandler> logger
) : IHandleMessages<PolicyPaidFor> {
	public async Task Handle(PolicyPaidFor policy, IMessageHandlerContext context) {
		// Every insurer's service hears about every policy. This one might not be ours.
		if (policy.Insurer != insurer.Name) return;

		// We've been switched off, or somebody's retried a message from last week.
		if (policy.ActivateBefore < DateTimeOffset.UtcNow) {
			logger.LogWarning("Too late to activate quote {Quote}.", policy.QuoteReference);
			return;
		}

		using var cancel = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken);
		cancel.CancelAfter(TimeSpan.FromSeconds(8));
		var policyNumber = await insurer.ActivateAsync(policy, cancel.Token);
		await context.Publish(new PolicyActivated(policy.PurchaseId, policyNumber));
	}
}