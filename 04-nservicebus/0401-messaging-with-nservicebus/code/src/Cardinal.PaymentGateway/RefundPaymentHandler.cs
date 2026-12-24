using Cardinal.Messages;

namespace Cardinal.PaymentGateway;

public class RefundPaymentHandler(PaymentClient payments) : IHandleMessages<RefundPayment> {
	// If this keeps failing, it goes to the error queue: we owe somebody money, and a person has to
	// sort it out.
	public async Task Handle(RefundPayment command, IMessageHandlerContext context) {
		await payments.RefundAsync(command.SessionId, context.CancellationToken);
		await context.Publish(new PaymentRefunded(command.PurchaseId));
	}
}