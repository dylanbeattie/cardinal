using System.Text.Json.Serialization;

namespace Cardinal.VehicleValuationService;

// Source-generated JSON for the valuation messages, so the service runs under Native AOT.
[JsonSerializable(typeof(ValuationRequest))]
[JsonSerializable(typeof(Valuation))]
partial class ValuationJsonContext : JsonSerializerContext;
