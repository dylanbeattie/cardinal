using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Cardinal.Messages;
using Cardinal.Plumbing;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Cardinal.WebApp.Controllers;

/// <summary>
/// Buying a policy. The ID in these URLs is the quote's, not the quote request's.
/// </summary>
[Route("payment/{id:guid}/[action]")]
public class PaymentController(
	CardinalDbContext db,
	IHttpClientFactory http,
	IConfiguration configuration,
	IMessageBus bus
) : Controller {
	private static readonly JsonSerializerOptions snakeCase = new(JsonSerializerDefaults.Web) {
		PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
	};

	[HttpPost]
	public IActionResult Start(Guid id) {
		var quote = db.Quotes
			.Include(quote => quote.QuoteRequest)
			.SingleOrDefault(quote => quote.Id == id);
		if (quote?.AnnualPremium is null) return NotFound();

		using var client = http.CreateClient();
		var url = $"{configuration["Payments:Url"]}/v1/sessions";
		using var response = client.Send(new HttpRequestMessage(HttpMethod.Post, url) {
			Headers = { Authorization = new("Bearer", configuration["Payments:ApiKey"]) },
			Content = JsonContent.Create(new {
				Amount = (long) (quote.AnnualPremium * 100),
				Currency = "GBP",
				Description = $"{quote.Insurer} car insurance for {quote.QuoteRequest!.Registration}",
				Reference = quote.Id,
				SuccessUrl = Url.Action(nameof(Complete), "Payment", new { id }, Request.Scheme),
				CancelUrl = Url.Action(nameof(Cancelled), "Payment", new { id }, Request.Scheme)
			})
		});
		response.EnsureSuccessStatusCode();
		var session = JsonSerializer.Deserialize<PaymentSessionReply>(
			response.Content.ReadAsStream(),
			JsonSerializerOptions.Web
		)!;

		quote.PaymentSessionId = session.Id;
		db.SaveChanges();
		return Redirect(session.PaymentUrl);
	}

	/// <summary>Where the payment service sends the customer after they've paid.</summary>
	[HttpGet]
	public async Task<IActionResult> Complete(Guid id) {
		var quote = db.Quotes
			.Include(quote => quote.QuoteRequest)
			.SingleOrDefault(quote => quote.Id == id);
		if (quote?.PaymentSessionId is null) return NotFound();

		// Anybody can visit this URL, so ask the payment service whether they've really paid.
		using var client = http.CreateClient();
		var url = $"{configuration["Payments:Url"]}/v1/sessions/{quote.PaymentSessionId}";
		using var response = client.Send(new HttpRequestMessage(HttpMethod.Get, url) {
			Headers = { Authorization = new("Bearer", configuration["Payments:ApiKey"]) }
		});
		response.EnsureSuccessStatusCode();
		var session = JsonSerializer.Deserialize<PaymentSessionReply>(
			response.Content.ReadAsStream(),
			JsonSerializerOptions.Web
		)!;
		if (session.Status != "paid") return RedirectToAction("Quotes", "Quote", new {
			id = quote.QuoteRequestId
		});

		quote.PaymentReference = session.PaymentReference;
		quote.PolicyNumber = quote.Insurer switch {
			"Aardvark" => ActivateAardvarkPolicy(quote),
			"Bullfrog" => ActivateBullfrogPolicy(quote),
			"Capybara" => ActivateCapybaraPolicy(quote),
			_ => throw new InvalidOperationException($"Unknown insurer: {quote.Insurer}")
		};

		var quoteRequest = quote.QuoteRequest!;
		var body = new StringBuilder();
		body.AppendLine($"Dear {quoteRequest.Title} {quoteRequest.LastName},");
		body.AppendLine();
		body.AppendLine($"Your {quoteRequest.Make} {quoteRequest.Model}, {quoteRequest.Registration}"
			+ $", is insured with {quote.Insurer} from {quoteRequest.StartDate:d MMMM yyyy}.");
		body.AppendLine();
		body.AppendLine($"* Policy number: {quote.PolicyNumber}");
		body.AppendLine($"* You paid: £{quote.AnnualPremium:N2}");
		body.AppendLine($"* Payment reference: {quote.PaymentReference}");
		body.AppendLine();
		body.AppendLine("Thank you for using Cardinal.");
		await bus.SendAsync(new SendEmail(
			quoteRequest.EmailAddress!,
			"Your car insurance policy",
			body.ToString()
		));
		await db.SaveChangesAsync();

		return View(quote);
	}

	/// <summary>Where the payment service sends the customer if they change their mind.</summary>
	[HttpGet]
	public IActionResult Cancelled(Guid id) {
		var quote = db.Quotes.Find(id);
		if (quote is null) return NotFound();
		return RedirectToAction("Quotes", "Quote", new { id = quote.QuoteRequestId });
	}

	private string ActivateAardvarkPolicy(Quote quote) {
		var credentials = $"{configuration["Aardvark:Username"]}:{configuration["Aardvark:Password"]}";
		using var client = http.CreateClient();
		var url = $"{configuration["Aardvark:Url"]}/api/v1/quotes/{quote.Reference}/activate";
		using var response = client.Send(new HttpRequestMessage(HttpMethod.Post, url) {
			Headers = {
				Authorization = new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(credentials)))
			},
			Content = JsonContent.Create(new { quote.PaymentReference })
		});
		response.EnsureSuccessStatusCode();
		return JsonSerializer.Deserialize<AardvarkPolicyReply>(
			response.Content.ReadAsStream(),
			JsonSerializerOptions.Web
		)!.PolicyNumber;
	}

	private string ActivateBullfrogPolicy(Quote quote) {
		var xml = new XElement("BindRequest", new XElement("PaymentReference", quote.PaymentReference));
		using var client = http.CreateClient();
		var url = $"{configuration["Bullfrog:Url"]}/quotes/{quote.Reference}/bind";
		using var response = client.Send(new HttpRequestMessage(HttpMethod.Post, url) {
			Headers = { Authorization = new("Bearer", configuration["Bullfrog:Token"]) },
			Content = new StringContent(xml.ToString(), Encoding.UTF8, "application/xml")
		});
		response.EnsureSuccessStatusCode();
		var reply = XDocument.Load(response.Content.ReadAsStream()).Root!;
		// Bullfrog's errors come back as 200 OK.
		if (reply.Attribute("Status")?.Value == "ERROR") throw new InvalidOperationException(
			$"Bullfrog: {reply.Element("Error")?.Value}"
		);
		return reply.Element("PolicyNumber")!.Value;
	}

	private string ActivateCapybaraPolicy(Quote quote) {
		using var client = http.CreateClient();
		var tokenUrl = $"{configuration["Capybara:Url"]}/oauth/token";
		using var tokenResponse = client.Send(new HttpRequestMessage(HttpMethod.Post, tokenUrl) {
			Content = new FormUrlEncodedContent([
				new("grant_type", "client_credentials"),
				new("client_id", configuration["Capybara:ClientId"]),
				new("client_secret", configuration["Capybara:ClientSecret"])
			])
		});
		tokenResponse.EnsureSuccessStatusCode();
		var token = JsonSerializer.Deserialize<CapybaraTokenReply>(
			tokenResponse.Content.ReadAsStream(),
			snakeCase
		)!;

		var url = $"{configuration["Capybara:Url"]}/v2/quotations/{quote.Reference}/policy";
		using var response = client.Send(new HttpRequestMessage(HttpMethod.Post, url) {
			Headers = { Authorization = new("Bearer", token.AccessToken) },
			Content = JsonContent.Create(new { quote.PaymentReference }, options: snakeCase)
		});
		response.EnsureSuccessStatusCode();
		return JsonSerializer.Deserialize<CapybaraReply<CapybaraPolicy>>(
			response.Content.ReadAsStream(),
			snakeCase
		)!.Data.PolicyId;
	}
}