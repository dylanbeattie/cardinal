using System.Text.Json.Serialization;

namespace Cardinal.WebApp.Data;

/// <summary>The kinds of fuel that insurers ask about.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<FuelType>))]
public enum FuelType {
	Petrol,
	Diesel,
	Hybrid,
	Electric,

	/// <summary>Anything else, such as LPG, or a fuel we've never heard of.</summary>
	Other
}