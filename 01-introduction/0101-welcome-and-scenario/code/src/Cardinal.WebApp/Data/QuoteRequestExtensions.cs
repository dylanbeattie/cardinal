using Cardinal.WebApp.Models;

namespace Cardinal.WebApp.Data;

public static class QuoteRequestExtensions {
	extension(QuoteRequest) {
		public static QuoteRequest FromVehicleReply(VehicleReply reply) => new() {
			Registration = reply.Registration,
			Make = reply.Make,
			Model = reply.Model,
			Colour = reply.PrimaryColour,
			FuelType = reply.FuelType switch {
				"Petrol" => FuelType.Petrol,
				"Diesel" => FuelType.Diesel,
				"Electric" => FuelType.Electric,
				"Hybrid Electric (Clean)" or "Electric Diesel" => FuelType.Hybrid,
				_ => FuelType.Other
			},
			BodyType = reply.BodyType,
			Transmission = reply.Transmission,
			YearOfManufacture = reply.ManufactureDate.Year,
			EngineSizeInCc = reply.EngineSize
		};
	}
}