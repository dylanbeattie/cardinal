using Microsoft.AspNetCore.SignalR;

namespace Cardinal.ExternalServices.Tests.Traffic;

/// <summary>Like Cardinal's QuotesHub. The last quote arrives once somebody's watching.</summary>
public class StubHub(StubCardinal cardinal) : Hub {
	public void Watch(Guid quoteRequestId) {
		cardinal.Watching = quoteRequestId;
		_ = Task.Run(async () => {
			await Task.Delay(100);
			cardinal.QuotesArrived = true;
			await cardinal.TellBrowserAsync();
		});
	}
}