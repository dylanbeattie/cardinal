namespace Cardinal.WebApp.Purchases;

/// <summary>Looks once a second for payments we should have heard about.</summary>
public class PaymentCheckWorker(
	IServiceScopeFactory scopes,
	ILogger<PaymentCheckWorker> logger
) : BackgroundService {
	protected override async Task ExecuteAsync(CancellationToken stopping) {
		using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
		while (await timer.WaitForNextTickAsync(stopping)) {
			try {
				await using var scope = scopes.CreateAsyncScope();
				await scope.ServiceProvider
					.GetRequiredService<PaymentChecker>()
					.CheckOverduePaymentsAsync(stopping);
			} catch (Exception exception) when (!stopping.IsCancellationRequested) {
				logger.LogError(
					exception,
					"Couldn't check the overdue payments. Trying again in a second."
				);
			}
		}
	}
}