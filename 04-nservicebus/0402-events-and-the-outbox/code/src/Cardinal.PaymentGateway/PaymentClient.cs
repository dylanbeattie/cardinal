using System.Net;
using System.Net.Http.Json;
using Cardinal.Plumbing;

namespace Cardinal.PaymentGateway;

/// <summary>Talks to the payment service.</summary>
public class PaymentClient(IHttpClientFactory http, IConfiguration configuration, Retry retry) {
	public Task<PaymentSession> GetSessionAsync(string id, CancellationToken stopping)
		=> retry.RunAsync($"check payment session {id}", async cancel => {
			using var response = await SendAsync(HttpMethod.Get, id, cancel);
			response.EnsureSuccessStatusCode();
			return (await response.Content.ReadFromJsonAsync<PaymentSession>(cancel))!;
		}, stopping);

	public Task RefundAsync(string id, CancellationToken stopping)
		=> retry.RunAsync($"refund payment session {id}", async cancel => {
			using var response = await SendAsync(HttpMethod.Post, $"{id}/refund", cancel);
			if (response.StatusCode == HttpStatusCode.Conflict) {
				// This session can't be refunded. If that's because it already has been, we've got what
				// we wanted.
				var session = await GetSessionAsync(id, cancel);
				if (session.Status == "refunded") return true;
			}
			response.EnsureSuccessStatusCode();
			return true;
		}, stopping);

	private async Task<HttpResponseMessage> SendAsync(
		HttpMethod method,
		string path,
		CancellationToken cancel
	) {
		using var client = http.CreateClient();
		using var request = new HttpRequestMessage(
			method,
			$"{configuration["Payments:Url"]}/v1/sessions/{path}"
		) {
			Headers = { Authorization = new("Bearer", configuration["Payments:ApiKey"]) }
		};
		return await client.SendAsync(request, cancel);
	}
}

/// <param name="Status">open, paid, cancelled, expired or refunded.</param>
public record PaymentSession(string Status, string? PaymentReference);