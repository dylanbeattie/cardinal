using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Cardinal.Plumbing;

/// <summary>
/// Tries something several times, waiting longer for it each time, with a longer gap after each
/// failure.
/// </summary>
public class Retry(
	IConfiguration configuration,
	PlumbingMetrics metrics,
	ILogger<Retry> logger
) {
	/// <summary>
	/// Returns the first successful result. If every attempt fails, throws the last exception.
	/// </summary>
	public async Task<T> RunAsync<T>(
		string description,
		Func<CancellationToken, Task<T>> action,
		CancellationToken stopping
	) {
		var attempts = configuration.GetValue("Retry:Attempts", 3);
		var timeout = TimeSpan.FromSeconds(configuration.GetValue("Retry:TimeoutSeconds", 5.0));
		var wait = TimeSpan.FromSeconds(configuration.GetValue("Retry:WaitSeconds", 1.0));

		for (var attempt = 1;; attempt++) {
			using var cancel = CancellationTokenSource.CreateLinkedTokenSource(stopping);
			cancel.CancelAfter(timeout);
			try {
				return await action(cancel.Token);
			} catch (Exception exception) when (!stopping.IsCancellationRequested) {
				var reason = cancel.IsCancellationRequested
					? $"no reply after {timeout.TotalSeconds} seconds"
					: exception.Message;
				logger.LogWarning(
					"Attempt {Attempt} of {Attempts} to {Description} failed: {Reason}",
					attempt,
					attempts,
					description,
					reason
				);
				if (attempt == attempts) throw;
				metrics.Retried();
			}
			timeout *= 2;
			await Task.Delay(wait, stopping);
			wait *= 2;
		}
	}
}
