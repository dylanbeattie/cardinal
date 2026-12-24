using Cardinal.Messages;

namespace Cardinal.PaymentGateway;

public class CheckPaymentHandler(PaymentClient payments) : IHandleMessages<CheckPayment> {
	public async Task Handle(CheckPayment command, IMessageHandlerContext context) {
		var session = await payments.GetSessionAsync(command.SessionId, context.CancellationToken);
		switch (session.Status) {
			case "paid":
				await context.Publish(
					new PaymentConfirmed(command.PurchaseId, session.PaymentReference!)
				);
				break;
			case "cancelled" or "expired":
				await context.Publish(new PaymentNotMade(command.PurchaseId));
				break;
			// If it's still open, there's no news yet. Somebody will ask us again.
		}
	}
}