using System.Diagnostics;
using System.Text;
using RabbitMQ.Client;

namespace Cardinal.Plumbing;

/// <summary>
/// Carries a trace from the program that sends a message to the one that handles it.
/// </summary>
internal static class MessageTracing {
	private const string HEADER = "traceparent";

	private static readonly ActivitySource source = new("Cardinal.Plumbing");

	public static Activity? StartSending(string type)
		=> source.StartActivity($"send {type}", ActivityKind.Producer);

	/// <summary>Carries on with the sender's trace, or starts a new one if there isn't one.</summary>
	public static Activity? StartHandling(
		string type,
		string queue,
		IReadOnlyBasicProperties message
	) {
		var activity = source.StartActivity(
			$"handle {type}",
			ActivityKind.Consumer,
			ReadHeader(message)
		);
		activity?.SetTag("messaging.system", "rabbitmq");
		activity?.SetTag("messaging.destination.name", queue);
		activity?.SetTag("messaging.message.id", message.MessageId);
		return activity;
	}

	public static void WriteHeader(BasicProperties message, string? traceParent) {
		if (traceParent is null) return;
		message.Headers = new Dictionary<string, object?> { [HEADER] = traceParent };
	}

	private static ActivityContext ReadHeader(IReadOnlyBasicProperties message) {
		if (message.Headers?.TryGetValue(HEADER, out var value) != true) return default;
		// We sent a string, but RabbitMQ gives us its bytes.
		var traceParent = value is byte[] bytes ? Encoding.UTF8.GetString(bytes) : null;
		return ActivityContext.TryParse(traceParent, null, isRemote: true, out var parent)
			? parent
			: default;
	}
}