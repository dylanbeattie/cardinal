using System.Threading.Channels;
using Microsoft.AspNetCore.SignalR.Client;

namespace Cardinal.TrafficSimulator;

/// <summary>
/// Does what quotes.js does: connects to Cardinal, and hears about it when there's something new.
/// </summary>
public sealed class QuotesWatcher : IAsyncDisposable {
	private readonly HubConnection connection;

	// Two messages at once only need one refresh, so there's never more than one waiting.
	private readonly Channel<bool> changes = Channel.CreateBounded<bool>(
		new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite }
	);

	public QuotesWatcher(Uri page) {
		connection = new HubConnectionBuilder()
			.WithUrl(new Uri(page, "/hubs/quotes"))
			.WithAutomaticReconnect()
			.Build();
		connection.On("QuotesChanged", () => changes.Writer.TryWrite(true));
	}

	public async Task StartAsync(Guid quoteRequestId, CancellationToken cancel) {
		connection.Reconnected += async _ => {
			await connection.InvokeAsync("Watch", quoteRequestId, cancel);
			changes.Writer.TryWrite(true);
		};
		await connection.StartAsync(cancel);
		await connection.InvokeAsync("Watch", quoteRequestId, cancel);
	}

	public async Task WaitForChangeAsync(CancellationToken cancel)
		=> await changes.Reader.ReadAsync(cancel);

	public ValueTask DisposeAsync() => connection.DisposeAsync();
}