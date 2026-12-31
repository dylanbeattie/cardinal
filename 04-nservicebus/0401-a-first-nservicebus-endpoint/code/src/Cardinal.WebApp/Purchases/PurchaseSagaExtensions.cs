using Cardinal.Messages;
using Cardinal.Plumbing;

namespace Cardinal.WebApp.Purchases;

public static class PurchaseSagaExtensions {
	extension(IServiceCollection services) {
		public IServiceCollection AddPurchaseMessageHandlers()
			=> services
				.AddMessageHandler<PaymentConfirmed, PurchaseSaga>()
				.AddMessageHandler<PaymentNotMade, PurchaseSaga>()
				.AddMessageHandler<PolicyActivated, PurchaseSaga>()
				.AddMessageHandler<PolicyActivationFailed, PurchaseSaga>()
				.AddMessageHandler<PaymentRefunded, PurchaseSaga>();
	}
}