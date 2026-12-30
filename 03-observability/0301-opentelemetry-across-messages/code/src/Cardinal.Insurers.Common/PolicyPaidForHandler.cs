using Cardinal.Messages;
using Cardinal.Plumbing;

namespace Cardinal.Insurers.Common;

public class PolicyPaidForHandler(
	IInsurer insurer,
	IMessageBus bus,
	Retry retry
) : IMessageHandler<PolicyPaidFor> {
	public async Task HandleAsync(PolicyPaidFor message, CancellationToken cancel) {
		// Every insurer's service hears about every policy. This one might not be ours.
		if (message.Insurer != insurer.Name) return;

		string policyNumber;
		try {
			policyNumber = await retry.RunAsync(
				$"activate {insurer.Name} quote {message.QuoteReference}",
				token => insurer.ActivateAsync(message, token),
				cancel
			);
		} catch (Exception) when (!cancel.IsCancellationRequested) {
			await bus.PublishAsync(new PolicyActivationFailed(message.PurchaseId), cancel);
			return;
		}
		await bus.PublishAsync(new PolicyActivated(message.PurchaseId, policyNumber), cancel);
	}
}