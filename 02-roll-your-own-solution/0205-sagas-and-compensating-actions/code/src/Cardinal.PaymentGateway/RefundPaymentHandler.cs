using Cardinal.Messages;
using Cardinal.Plumbing;

namespace Cardinal.PaymentGateway;

public class RefundPaymentHandler(
	PaymentClient payments,
	IMessageBus bus
) : IMessageHandler<RefundPayment> {
	// If this fails, we don't publish anything. RabbitMQ gives us the message again, and in the end
	// it's a dead letter: we owe somebody money, and a person has to sort it out.
	public async Task HandleAsync(RefundPayment command, CancellationToken cancel) {
		await payments.RefundAsync(command.SessionId, cancel);
		await bus.PublishAsync(new PaymentRefunded(command.PurchaseId), cancel);
	}
}