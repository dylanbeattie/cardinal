using System.Net.Http.Headers;
using System.Text;
using System.Xml.Linq;
using Cardinal.Insurers.Common;
using Cardinal.Messages;

namespace Cardinal.Insurers.Bullfrog;

/// <summary>
/// XML, a bearer token, and pence. Takes a few seconds, so we have to keep asking.
/// </summary>
public class BullfrogInsurer(IHttpClientFactory http, IConfiguration configuration) : IInsurer {
	public string Name => "Bullfrog";

	public async Task<InsurerQuote>
		GetQuoteAsync(QuoteRequested request, CancellationToken cancel) {
		var authorization =
			new AuthenticationHeaderValue("Bearer", configuration["Bullfrog:Token"]);

		using var client = http.CreateClient();
		var url = $"{configuration["Bullfrog:Url"]}/quotes";

		var xml = request.ToBullfrogXml();
		using var response = await client.SendAsync(new HttpRequestMessage(HttpMethod.Post, url) {
			Headers = { Authorization = authorization },
			Content = new StringContent(xml.ToString(), Encoding.UTF8, "application/xml")
		}, cancel);
		response.EnsureSuccessStatusCode();
		await using var stream = await response.Content.ReadAsStreamAsync(cancel);
		var reply = (await XDocument.LoadAsync(stream, LoadOptions.None, cancel)).Root!;
		// Bullfrog's errors come back as 200 OK.
		if (reply.Attribute("Status")?.Value == "ERROR")
			throw new InvalidOperationException(
				$"Bullfrog: {reply.Element("Error")?.Value}"
			);
		var reference = reply.Element("Reference")!.Value;

		// Bullfrog takes a few seconds to work out a price, so keep asking until it's ready.
		while (true) {
			var pollUrl = $"{configuration["Bullfrog:Url"]}/quotes/{reference}";
			using var poll = await client.SendAsync(new HttpRequestMessage(HttpMethod.Get, pollUrl) {
				Headers = { Authorization = authorization }
			}, cancel);
			poll.EnsureSuccessStatusCode();
			await using var pollStream = await poll.Content.ReadAsStreamAsync(cancel);
			reply = (await XDocument.LoadAsync(pollStream, LoadOptions.None, cancel)).Root!;
			if (reply.Attribute("Status")?.Value == "ERROR")
				throw new InvalidOperationException(
					$"Bullfrog: {reply.Element("Error")?.Value}"
				);
			if (reply.Attribute("Status")?.Value != "PENDING") break;
			await Task.Delay(TimeSpan.FromSeconds(1), cancel);
		}

		return new(
			reference,
			(decimal?) reply.Element("PremiumPence") / 100,
			(decimal?) reply.Element("ExcessPence") / 100,
			reply.Element("DeclineReason")?.Value
		);
	}
}