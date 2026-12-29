using Cardinal.WebApp.Models;

namespace Cardinal.WebApp.Data;

public static class QuoteRequestExtensions {
	extension(QuoteRequest request) {
		public void UpdateFromVehicleReply(VehicleReply? reply) {
			if (reply == null) return;
			request.Registration = reply.Registration;
			request.Make = reply.Make;
			request.Model = reply.Model;
			request.Colour = reply.PrimaryColour;
			request.FuelType = reply.FuelType switch {
				"Petrol" => FuelType.Petrol,
				"Diesel" => FuelType.Diesel,
				"Electric" => FuelType.Electric,
				"Hybrid Electric (Clean)" or "Electric Diesel" => FuelType.Hybrid,
				_ => FuelType.Other
			};
			request.BodyType = reply.BodyType;
			request.Transmission = reply.Transmission;
			request.YearOfManufacture = reply.ManufactureDate.Year;
			request.EngineSizeInCc = reply.EngineSize;
		}
	}
}
