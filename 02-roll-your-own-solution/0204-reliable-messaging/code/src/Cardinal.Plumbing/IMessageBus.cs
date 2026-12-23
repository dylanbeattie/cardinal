using Cardinal.Messages;

namespace Cardinal.Plumbing;

public interface IMessageBus {
	/// <summary>Asks for something to happen.</summary>
	Task SendAsync<T>(T command, CancellationToken cancel = default) where T : ICommand;

	/// <summary>Says that something has happened.</summary>
	Task PublishAsync<T>(T @event, CancellationToken cancel = default) where T : IEvent;
}
