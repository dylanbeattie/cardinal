using Cardinal.Messages;

namespace Cardinal.PaymentGateway;

public class CheckPaymentHandler(PaymentClient payments) : IHandleMessages<CheckPayment> {
	public async Task Handle(CheckPayment message, IMessageHandlerContext context) {
		var session = await payments.GetSessionAsync(message.SessionId, context.CancellationToken);
		switch (session.Status) {
			case "paid":
				await context.Publish(
					new PaymentConfirmed(message.PurchaseId, session.PaymentReference!)
				);
				break;
			case "cancelled" or "expired":
				await context.Publish(new PaymentNotMade(message.PurchaseId));
				break;
			// If it's still open, there's no news yet. Somebody will ask us again.
		}
	}
}