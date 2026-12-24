using Cardinal.Messages;
using Cardinal.Plumbing;

namespace Cardinal.QuoteService;

public class PolicyPaidForHandler(
	IInsurer insurer,
	IMessageBus bus,
	Retry retry
) : IMessageHandler<PolicyPaidFor> {
	public async Task HandleAsync(PolicyPaidFor policy, CancellationToken stopping) {
		// Every insurer's service hears about every policy. This one might not be ours.
		if (policy.Insurer != insurer.Name) return;

		string policyNumber;
		try {
			policyNumber = await retry.RunAsync(
				$"activate {insurer.Name} quote {policy.QuoteReference}",
				cancel => insurer.ActivateAsync(policy, cancel),
				stopping
			);
		} catch (Exception) when (!stopping.IsCancellationRequested) {
			await bus.PublishAsync(new PolicyActivationFailed(policy.PurchaseId), stopping);
			return;
		}
		await bus.PublishAsync(new PolicyActivated(policy.PurchaseId, policyNumber), stopping);
	}
}