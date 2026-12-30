using System.Net;
using System.Text.Json;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;

namespace Cardinal.TrafficSimulator;

/// <summary>
/// One customer's browser, with its own cookies and connections. It times every request, and counts
/// the ones that fail.
/// </summary>
public sealed class Browser(Statistics statistics) : IDisposable {
	private readonly HttpClient http = new(new SocketsHttpHandler {
		CookieContainer = new(),
		AutomaticDecompression = DecompressionMethods.All
	});

	private readonly HtmlParser parser = new();

	/// <summary>The step to count requests against: the page that the customer's on.</summary>
	public Step Step { get; set; }

	public Task<Page> GetAsync(Uri url, CancellationToken cancel)
		=> LoadAsync(new(HttpMethod.Get, url), cancel);

	public Task<Page> SubmitAsync(
		Page page,
		IHtmlFormElement form,
		IDictionary<string, string> values,
		CancellationToken cancel
	) {
		// A form with no action goes back to the page that it's on.
		var url = new Uri(page.Url, form.GetAttribute("action") ?? "");
		return LoadAsync(new(HttpMethod.Post, url) {
			Content = new FormUrlEncodedContent(values)
		}, cancel);
	}

	/// <summary>Part of a page, for a script to add to the one it's on.</summary>
	public async Task<IHtmlDocument> GetFragmentAsync(Uri url, CancellationToken cancel) {
		var (_, body) = await SendAsync(new(HttpMethod.Get, url), cancel);
		return parser.ParseDocument(body);
	}

	/// <summary>One value from some JSON, such as the status of a lookup.</summary>
	public async Task<string?> GetValueAsync(Uri url, string name, CancellationToken cancel) {
		var (_, body) = await SendAsync(new(HttpMethod.Get, url), cancel);
		using var json = JsonDocument.Parse(body);
		return json.RootElement.GetProperty(name).GetString();
	}

	private async Task<Page> LoadAsync(HttpRequestMessage message, CancellationToken cancel) {
		var (url, body) = await SendAsync(message, cancel);
		return new(url, parser.ParseDocument(body));
	}

	/// <summary>Sends a request, and follows any redirects. The time includes all of them.</summary>
	private async Task<(Uri Url, string Body)> SendAsync(
		HttpRequestMessage message,
		CancellationToken cancel
	) {
		var description = $"{message.Method} {Describe(message.RequestUri!)}";
		using var request = statistics.StartRequest(Step);
		try {
			using var response = await http.SendAsync(message, cancel);
			var body = await response.Content.ReadAsStringAsync(cancel);
			// After a redirect, this is where we ended up.
			var url = response.RequestMessage!.RequestUri!;
			if (response.IsSuccessStatusCode) {
				request.Succeeded();
				return (url, body);
			}
			throw new VisitFailedException($"{description}: HTTP {(int) response.StatusCode}");
		} catch (OperationCanceledException) when (!cancel.IsCancellationRequested) {
			throw new VisitFailedException($"{description}: no answer in {http.Timeout.TotalSeconds}s");
		} catch (HttpRequestException exception) {
			throw new VisitFailedException($"{description}: {exception.HttpRequestError}");
		}
	}

	/// <summary>The path, without IDs, so that we can count errors that are the same.</summary>
	private static string Describe(Uri url) {
		var parts = url.AbsolutePath.Split('/').Select(part => part switch {
			_ when Guid.TryParse(part, out _) => "{id}",
			_ when part.StartsWith("ps_") => "{id}",
			_ => part
		});
		return String.Join('/', parts);
	}

	public void Dispose() => http.Dispose();
}