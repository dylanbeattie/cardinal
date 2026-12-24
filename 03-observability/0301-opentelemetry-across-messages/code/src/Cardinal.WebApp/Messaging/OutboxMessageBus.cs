using Cardinal.Messages;
using Cardinal.Plumbing;
using Cardinal.WebApp.Data;

namespace Cardinal.WebApp.Messaging;

/// <summary>
/// Doesn't send anything. It adds the message to the database, to be saved with whatever else we're
/// changing. OutboxDispatcher sends it afterwards.
/// </summary>
public class OutboxMessageBus(CardinalDbContext db) : IMessageBus {
	public Task SendAsync<T>(T command, CancellationToken cancel = default) where T : ICommand
		=> Add(MessageEnvelope.For(command));

	public Task PublishAsync<T>(T @event, CancellationToken cancel = default) where T : IEvent
		=> Add(MessageEnvelope.For(@event));

	private Task Add(MessageEnvelope message) {
		db.OutboxMessages.Add(new() {
			MessageId = message.MessageId,
			Type = message.Type,
			IsEvent = message.IsEvent,
			Body = message.Body,
			TraceParent = message.TraceParent
		});
		return Task.CompletedTask;
	}
}