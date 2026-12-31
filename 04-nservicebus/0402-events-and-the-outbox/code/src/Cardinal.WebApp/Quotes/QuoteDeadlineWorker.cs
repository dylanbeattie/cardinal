namespace Cardinal.WebApp.Quotes;

/// <summary>Looks once a second for quote rounds that have run out of time.</summary>
public class QuoteDeadlineWorker(
	IServiceScopeFactory scopes,
	ILogger<QuoteDeadlineWorker> logger
) : BackgroundService {
	protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
		using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
		while (await timer.WaitForNextTickAsync(stoppingToken)) {
			try {
				await using var scope = scopes.CreateAsyncScope();
				await scope.ServiceProvider
					.GetRequiredService<QuoteAggregator>()
					.CompleteOverdueRoundsAsync(stoppingToken);
			} catch (Exception exception) when (!stoppingToken.IsCancellationRequested) {
				logger.LogError(
					exception,
					"Couldn't complete the overdue quotes. Trying again in a second."
				);
			}
		}
	}
}