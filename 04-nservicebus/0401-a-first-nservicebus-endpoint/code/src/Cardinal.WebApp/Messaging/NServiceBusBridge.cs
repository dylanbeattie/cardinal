using System.Diagnostics;
using System.Text.Json;
using Cardinal.Messages;
using Cardinal.Plumbing;

namespace Cardinal.WebApp.Messaging;

/// <summary>Takes emails from our outbox, and sends them with NServiceBus.</summary>
public class NServiceBusBridge(IMessageSession session) {
	private static readonly ActivitySource source = new("Cardinal.Bridge");

	public async Task SendEmailAsync(MessageEnvelope envelope, CancellationToken cancel) {
		// NServiceBus carries on with the current trace, so go back to the one we saved.
		ActivityContext.TryParse(envelope.TraceParent, null, out var parent);
		using var activity = source.StartActivity("bridge SendEmail", ActivityKind.Internal, parent);

		var email = JsonSerializer.Deserialize<SendEmail>(envelope.Body, JsonSerializerOptions.Web)!;
		var options = new SendOptions();
		// If we send this again, it has the same ID.
		options.SetMessageId(envelope.MessageId.ToString());
		await session.Send(email, options, cancel);
	}
}
