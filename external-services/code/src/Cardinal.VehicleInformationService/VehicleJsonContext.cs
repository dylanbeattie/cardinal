using System.Text.Json.Serialization;

namespace Cardinal.VehicleInformationService;

// Source-generated JSON for the vehicle record, so the service runs under Native AOT.
[JsonSerializable(typeof(Vehicle))]
partial class VehicleJsonContext : JsonSerializerContext;
