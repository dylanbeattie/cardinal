using System.Diagnostics;
using System.Text.Json;
using Cardinal.Messages;

namespace Cardinal.Plumbing;

/// <summary>
/// A message that's ready to send: its JSON, and what RabbitMQ needs to know about it.
/// </summary>
/// <param name="TraceParent">Which trace this message is part of, and where in it.</param>
public record MessageEnvelope(
	Guid MessageId,
	string Type,
	bool IsEvent,
	string Body,
	string? TraceParent = null
) {
	public static MessageEnvelope For<T>(T message) {
		using var activity = MessageTracing.StartSending(typeof(T).Name);
		return new(
			Guid.NewGuid(),
			typeof(T).Name,
			message is IEvent,
			JsonSerializer.Serialize(message, JsonSerializerOptions.Web),
			Activity.Current?.Id
		);
	}
}