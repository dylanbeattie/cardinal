using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cardinal.PaymentService;

// Source-generated JSON for every message the payment service reads or writes, so it runs under Native AOT.
// CallbackSender uses it directly, with web defaults (camelCase), to match the API's responses.
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(CreateSessionRequest))]
[JsonSerializable(typeof(SessionResponse))]
[JsonSerializable(typeof(PaymentEvent))]
partial class PaymentJsonContext : JsonSerializerContext;
