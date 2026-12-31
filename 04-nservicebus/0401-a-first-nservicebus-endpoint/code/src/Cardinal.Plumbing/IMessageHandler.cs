namespace Cardinal.Plumbing;

public interface IMessageHandler<in T> {
	Task HandleAsync(T message, CancellationToken cancel);
}
