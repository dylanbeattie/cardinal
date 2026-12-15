using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Cardinal.FailureSimulator;

// Everything the library sends as JSON goes through its own serializer context, so it works
// whatever JSON options (or source-generated contexts, or AOT) the host service uses.
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(FailureSettings))]
[JsonSerializable(typeof(ProblemDetails))]
[JsonSerializable(typeof(HttpValidationProblemDetails))]
partial class FailureJsonContext : JsonSerializerContext;
