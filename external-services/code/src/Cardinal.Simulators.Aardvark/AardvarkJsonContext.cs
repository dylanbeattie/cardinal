using System.Text.Json.Serialization;

namespace Cardinal.Simulators.Aardvark;

// Source-generated JSON for every message Aardvark reads or writes, so the service runs under Native AOT.
// The naming and null-handling options come from the host's JSON options, set in AardvarkService.
[JsonSerializable(typeof(QuoteRequest))]
[JsonSerializable(typeof(QuoteResponse))]
[JsonSerializable(typeof(ActivationRequest))]
[JsonSerializable(typeof(PolicyResponse))]
partial class AardvarkJsonContext : JsonSerializerContext;
