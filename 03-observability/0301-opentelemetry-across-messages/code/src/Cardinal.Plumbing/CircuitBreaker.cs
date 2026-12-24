using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Cardinal.Plumbing;

/// <summary>
/// Stops us calling something that's obviously down, and checks now and then to see whether it's
/// back.
/// </summary>
public class CircuitBreaker(
	IConfiguration configuration,
	TimeProvider clock,
	ILogger<CircuitBreaker> logger
) {
	private readonly Lock padlock = new();
	private int failures;
	private DateTimeOffset? openUntil;

	public async Task<T> RunAsync<T>(Func<Task<T>> action) {
		CheckCircuit();
		try {
			var result = await action();
			Close();
			return result;
		} catch {
			RecordFailure();
			throw;
		}
	}

	private void CheckCircuit() {
		lock (padlock) {
			if (openUntil is null) return;
			if (clock.GetUtcNow() < openUntil) throw new CircuitOpenException();
			// Time to try again, but with one call, not all of them. Everybody else waits to see how it
			// goes.
			openUntil = clock.GetUtcNow() + BreakTime;
			logger.LogInformation("The circuit is half open. Trying one call.");
		}
	}

	private void Close() {
		lock (padlock) {
			if (openUntil is not null) logger.LogInformation("It worked. The circuit is closed.");
			failures = 0;
			openUntil = null;
		}
	}

	private void RecordFailure() {
		lock (padlock) {
			failures++;
			if (failures < configuration.GetValue("CircuitBreaker:Failures", 3)) return;
			openUntil = clock.GetUtcNow() + BreakTime;
			logger.LogWarning(
				"{Failures} failures in a row. The circuit is open for {Seconds} seconds.",
				failures,
				BreakTime.TotalSeconds
			);
		}
	}

	private TimeSpan BreakTime
		=> TimeSpan.FromSeconds(configuration.GetValue("CircuitBreaker:BreakSeconds", 30.0));
}

/// <summary>We didn't even try, because we don't expect it to work.</summary>
public class CircuitOpenException() : Exception("The circuit is open.");