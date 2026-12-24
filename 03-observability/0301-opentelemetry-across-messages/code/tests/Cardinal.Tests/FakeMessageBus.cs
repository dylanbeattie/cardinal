using Cardinal.Messages;
using Cardinal.Plumbing;

namespace Cardinal.Tests;

/// <summary>Keeps messages instead of sending them.</summary>
internal sealed class FakeMessageBus : IMessageBus {
	public List<object> Messages { get; } = [];

	public List<SendEmail> Emails => Messages.OfType<SendEmail>().ToList();

	public Task SendAsync<T>(T command, CancellationToken cancel = default) where T : ICommand
		=> Keep(command);

	public Task PublishAsync<T>(T @event, CancellationToken cancel = default) where T : IEvent
		=> Keep(@event);

	private Task Keep(object message) {
		lock (Messages) Messages.Add(message);
		return Task.CompletedTask;
	}
}