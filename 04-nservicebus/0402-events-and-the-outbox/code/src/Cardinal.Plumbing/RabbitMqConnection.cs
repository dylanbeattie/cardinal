using Microsoft.Extensions.Configuration;
using RabbitMQ.Client;

namespace Cardinal.Plumbing;

/// <summary>
/// This application's one connection to RabbitMQ. It opens the first time somebody needs a channel.
/// </summary>
public sealed class RabbitMqConnection(IConfiguration configuration) : IAsyncDisposable {
	private readonly Lazy<Task<IConnection>> connection = new(() => {
		var url = configuration.GetConnectionString("rabbitmq")
			?? throw new InvalidOperationException(
				"There's no connection string for RabbitMQ. Run Cardinal.AppHost, which sets one."
			);
		return new ConnectionFactory { Uri = new(url) }.CreateConnectionAsync();
	});

	public async Task<IChannel> CreateChannelAsync(
		CreateChannelOptions options,
		CancellationToken cancel
	)
		=> await (await connection.Value).CreateChannelAsync(options, cancel);

	public async ValueTask DisposeAsync() {
		if (connection.IsValueCreated) await (await connection.Value).DisposeAsync();
	}
}
