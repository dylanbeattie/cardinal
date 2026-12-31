using Cardinal.Messages;
using Cardinal.Plumbing;

namespace Cardinal.PaymentGateway;

public class CheckPaymentHandler(
	PaymentClient payments,
	IMessageBus bus
) : IMessageHandler<CheckPayment> {
	public async Task HandleAsync(CheckPayment message, CancellationToken cancel) {
		var session = await payments.GetSessionAsync(message.SessionId, cancel);
		switch (session.Status) {
			case "paid":
				await bus.PublishAsync(
					new PaymentConfirmed(message.PurchaseId, session.PaymentReference!),
					cancel
				);
				break;
			case "cancelled" or "expired":
				await bus.PublishAsync(new PaymentNotMade(message.PurchaseId), cancel);
				break;
			// If it's still open, there's no news yet. Somebody will ask us again.
		}
	}
}