using System.Text.Json;
using Cardinal.Messages;

namespace Cardinal.Plumbing;

/// <summary>
/// A message that's ready to send: its JSON, and what RabbitMQ needs to know about it.
/// </summary>
public record MessageEnvelope(Guid MessageId, string Type, bool IsEvent, string Body) {
	public static MessageEnvelope For<T>(T message)
		=> new(
			Guid.NewGuid(),
			typeof(T).Name,
			message is IEvent,
			JsonSerializer.Serialize(message, JsonSerializerOptions.Web)
		);
}