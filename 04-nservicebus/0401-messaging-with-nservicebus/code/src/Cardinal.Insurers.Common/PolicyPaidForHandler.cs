using Cardinal.Messages;
using Cardinal.Plumbing;

namespace Cardinal.Insurers.Common;

public class PolicyPaidForHandler(IInsurer insurer) : IHandleMessages<PolicyPaidFor> {
	private static readonly TimeSpan timeout = TimeSpan.FromSeconds(8);

	public async Task Handle(PolicyPaidFor message, IMessageHandlerContext context) {
		// Every insurer's service hears about every policy. This one might not be ours.
		if (message.Insurer != insurer.Name) return;

		string policyNumber;
		try {
			using var cancel = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken);
			cancel.CancelAfter(timeout);
			policyNumber = await insurer.ActivateAsync(message, cancel.Token);
		} catch (Exception) when (context.IsLastTry) {
			await context.Publish(new PolicyActivationFailed(message.PurchaseId));
			return;
		}
		await context.Publish(new PolicyActivated(message.PurchaseId, policyNumber));
	}
}