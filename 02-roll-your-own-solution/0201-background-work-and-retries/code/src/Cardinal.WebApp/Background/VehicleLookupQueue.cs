using System.Threading.Channels;

namespace Cardinal.WebApp.Background;

public class VehicleLookupQueue(int capacity = 100) {
	private readonly Channel<VehicleLookupRequest> channel
		= Channel.CreateBounded<VehicleLookupRequest>(capacity);

	public IAsyncEnumerable<VehicleLookupRequest> Dequeue(CancellationToken token)
		=> channel.Reader.ReadAllAsync(token);

	public bool Enqueue(VehicleLookupRequest request)
		=> channel.Writer.TryWrite(request);
}