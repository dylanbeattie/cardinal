using System.Net.Http.Json;

namespace Cardinal.PaymentService;

/// <summary>
/// Tells a session's callback URL that it's been paid. It tries once and logs what happened: the client
/// can always check the session's status instead.
/// </summary>
public sealed class CallbackSender(HttpClient client, ILogger<CallbackSender> logger) {
	public async Task SendAsync(Uri url, PaymentEvent paymentEvent) {
		try {
			using var response = await client.PostAsJsonAsync(url, paymentEvent, PaymentJsonContext.Default.PaymentEvent);
			logger.LogInformation("Callback for {Session} to {Url}: {Status}", paymentEvent.Session.Id, url, (int) response.StatusCode);
		} catch (Exception e) when (e is HttpRequestException or TaskCanceledException) {
			logger.LogWarning("Callback for {Session} to {Url} failed: {Message}", paymentEvent.Session.Id, url, e.Message);
		}
	}
}
