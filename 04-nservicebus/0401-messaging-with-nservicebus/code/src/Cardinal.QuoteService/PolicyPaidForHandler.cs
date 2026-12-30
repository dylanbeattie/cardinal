using Cardinal.Messages;
using Cardinal.Plumbing;

namespace Cardinal.QuoteService;

public class PolicyPaidForHandler(IInsurer insurer) : IHandleMessages<PolicyPaidFor> {
	private static readonly TimeSpan timeout = TimeSpan.FromSeconds(8);

	public async Task Handle(PolicyPaidFor policy, IMessageHandlerContext context) {
		// Every insurer's service hears about every policy. This one might not be ours.
		if (policy.Insurer != insurer.Name) return;

		string policyNumber;
		try {
			using var cancel = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken);
			cancel.CancelAfter(timeout);
			policyNumber = await insurer.ActivateAsync(policy, cancel.Token);
		} catch (Exception) when (context.IsLastTry) {
			await context.Publish(new PolicyActivationFailed(policy.PurchaseId));
			return;
		}
		await context.Publish(new PolicyActivated(policy.PurchaseId, policyNumber));
	}
}