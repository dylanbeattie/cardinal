using Cardinal.WebApp.Models;

namespace Cardinal.WebApp.Data;

public static class QuoteRequestExtensions {
	extension(QuoteRequest quoteRequest) {
		public void UpdateFromVehicleReply(VehicleReply? reply) {
			if (reply == null) return;
			quoteRequest.Registration = reply.Registration;
			quoteRequest.Make = reply.Make;
			quoteRequest.Model = reply.Model;
			quoteRequest.Colour = reply.PrimaryColour;
			quoteRequest.FuelType = reply.FuelType switch {
				"Petrol" => FuelType.Petrol,
				"Diesel" => FuelType.Diesel,
				"Electric" => FuelType.Electric,
				"Hybrid Electric (Clean)" or "Electric Diesel" => FuelType.Hybrid,
				_ => FuelType.Other
			};
			quoteRequest.BodyType = reply.BodyType;
			quoteRequest.Transmission = reply.Transmission;
			quoteRequest.YearOfManufacture = reply.ManufactureDate.Year;
			quoteRequest.EngineSizeInCc = reply.EngineSize;
		}
	}
}
