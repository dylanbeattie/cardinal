using Cardinal.Messages;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Messaging;
using Cardinal.WebApp.Models;
using Cardinal.WebApp.Purchases;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NServiceBus.TransactionalSession;

namespace Cardinal.WebApp.Controllers;

[Route("purchase/{id:guid}/[action]")]
public class PurchaseController(
	CardinalDbContext db,
	IHttpClientFactory http,
	IConfiguration configuration,
	IServiceScopeFactory scopes,
	ITransactionalSession bus
) : Controller {
	/// <summary>
	/// Sends the customer to pay. The ID here is the quote's; everywhere else it's the purchase's.
	/// </summary>
	[HttpPost("/quote/{id:guid}/buy")]
	public async Task<IActionResult> Buy(Guid id) {
		var quote = await db.Quotes
			.Include(quote => quote.QuoteRequest)
			.SingleOrDefaultAsync(quote => quote.Id == id);
		if (quote?.AnnualPremium is null) return NotFound();

		// If they've already started, carry on with that one, so that nobody can pay twice for the same
		// policy.
		var purchase = await FindLatestPurchase(id);
		if (purchase is null or { State: PurchaseState.Cancelled or PurchaseState.Refunded }) {
			purchase = new() {
				Id = Guid.NewGuid(),
				QuoteId = id,
				Attempt = (purchase?.Attempt ?? 0) + 1
			};
			db.Purchases.Add(purchase);
		}
		if (purchase.State == PurchaseState.Starting) {
			try {
				await db.SaveChangesAsync();
				var payment = await CreatePaymentSession(purchase, quote);
				purchase = await StartPurchase(purchase.Id, quote, payment);
			} catch (DbUpdateException) {
				// Two clicks at the same moment, and the other one got there first. Use theirs.
				db.ChangeTracker.Clear();
				purchase = (await FindLatestPurchase(id))!;
			}
		}

		if (purchase.State == PurchaseState.AwaitingPayment) return Redirect(purchase.PaymentUrl!);
		return RedirectToAction(nameof(Progress), new { purchase.Id });
	}

	/// <summary>
	/// Where the payment service sends the customer, whether they've paid or changed their mind.
	/// Anybody can visit this URL, so it proves nothing. We ask the payment service what really
	/// happened.
	/// </summary>
	[HttpGet]
	[RequiresTransactionalSession]
	public async Task<IActionResult> Return(Guid id) {
		var purchase = await db.Purchases.FindAsync(id);
		if (purchase is null) return NotFound();
		if (purchase.State == PurchaseState.AwaitingPayment) {
			await bus.Send(new CheckPayment(id, purchase.PaymentSessionId!));
			await db.SaveChangesAsync();
		}
		return RedirectToAction(nameof(Progress), new { id });
	}

	[HttpGet]
	public async Task<IActionResult> Progress(Guid id) {
		var purchase = await db.Purchases
			.Include(purchase => purchase.Quote!.QuoteRequest)
			.SingleOrDefaultAsync(purchase => purchase.Id == id);
		if (purchase is null) return NotFound();
		return View(purchase);
	}

	/// <summary>For the script on the progress page.</summary>
	[HttpGet]
	public async Task<IActionResult> State(Guid id) {
		var purchase = await db.Purchases.FindAsync(id);
		if (purchase is null) return NotFound();
		return Json(new { State = purchase.State.ToString() });
	}

	/// <summary>
	/// Saves where the customer has gone to pay, and starts a saga to keep an eye on them. If we did
	/// one without the other, somebody could pay, and nobody would notice.
	/// </summary>
	private async Task<Purchase> StartPurchase(Guid id, Quote quote, PaymentSessionReply payment) {
		var cancel = HttpContext.RequestAborted;
		await using var scope = scopes.CreateAsyncScope();
		var session = scope.ServiceProvider.GetRequiredService<ITransactionalSession>();
		await session.OpenAsync(cancel);
		var db = scope.ServiceProvider.GetRequiredService<CardinalDbContext>();
		var purchase = (await db.LockPurchaseAsync(id, cancel))!;
		if (purchase.State == PurchaseState.Starting) {
			purchase.PaymentSessionId = payment.Id;
			purchase.PaymentUrl = payment.PaymentUrl;
			purchase.State = PurchaseState.AwaitingPayment;
			await session.Send(
				new StartPurchase(id, payment.Id, quote.Insurer, quote.Reference!),
				cancel
			);
			await db.SaveChangesAsync(cancel);
		}
		await session.Commit(cancel);
		return purchase;
	}

	private Task<Purchase?> FindLatestPurchase(Guid quoteId)
		=> db.Purchases
			.Where(purchase => purchase.QuoteId == quoteId)
			.OrderByDescending(purchase => purchase.Attempt)
			.FirstOrDefaultAsync();

	private async Task<PaymentSessionReply> CreatePaymentSession(Purchase purchase, Quote quote) {
		var returnUrl = Url.Action(nameof(Return), "Purchase", new { purchase.Id }, Request.Scheme);
		using var client = http.CreateClient();
		var url = $"{configuration["Payments:Url"]}/v1/sessions";
		using var response = await client.SendAsync(new HttpRequestMessage(HttpMethod.Post, url) {
			Headers = { Authorization = new("Bearer", configuration["Payments:ApiKey"]) },
			Content = JsonContent.Create(new {
				Amount = (long) (quote.AnnualPremium! * 100),
				Currency = "GBP",
				Description = $"{quote.Insurer} car insurance for {quote.QuoteRequest!.Registration}",
				Reference = purchase.Id,
				SuccessUrl = returnUrl,
				CancelUrl = returnUrl
			})
		});
		response.EnsureSuccessStatusCode();
		return (await response.Content.ReadFromJsonAsync<PaymentSessionReply>())!;
	}
}