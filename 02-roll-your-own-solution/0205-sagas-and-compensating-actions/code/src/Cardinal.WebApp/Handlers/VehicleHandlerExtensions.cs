using Cardinal.Messages;
using Cardinal.Plumbing;

namespace Cardinal.WebApp.Handlers;

public static class VehicleHandlerExtensions {
	extension(IServiceCollection services) {
		public IServiceCollection AddVehicleMessageHandlers()
			=> services
				.AddMessageHandler<VehicleFound, VehicleHandler>()
				.AddMessageHandler<VehicleNotRecognised, VehicleHandler>()
				.AddMessageHandler<VehicleLookupFailed, VehicleHandler>();
	}
}