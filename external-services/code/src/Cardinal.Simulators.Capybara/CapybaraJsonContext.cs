using System.Text.Json.Serialization;

namespace Cardinal.Simulators.Capybara;

// Source-generated JSON for every message Capybara reads or writes, so the service runs under Native AOT.
// The options match the host's JSON options, set in CapybaraService: replies that need their own status
// code use this context directly, with Results.Json.
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(QuotationRequest))]
[JsonSerializable(typeof(PolicyRequest))]
[JsonSerializable(typeof(Envelope<Quotation>))]
[JsonSerializable(typeof(Envelope<PolicyDetails>))]
[JsonSerializable(typeof(Envelope<object>))]
[JsonSerializable(typeof(TokenResponse))]
[JsonSerializable(typeof(OAuthError))]
partial class CapybaraJsonContext : JsonSerializerContext;
