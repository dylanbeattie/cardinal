using Cardinal.Messages;
using Cardinal.Plumbing;

namespace Cardinal.WebApp.Handlers;

public static class ValuationHandlerExtensions {
	extension(IServiceCollection services) {
		public IServiceCollection AddValuationMessageHandlers()
			=> services
				.AddMessageHandler<VehicleValued, ValuationHandler>()
				.AddMessageHandler<VehicleValuationFailed, ValuationHandler>();
	}
}