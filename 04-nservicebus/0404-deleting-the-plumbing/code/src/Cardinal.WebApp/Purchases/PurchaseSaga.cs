using System.Text;
using Cardinal.Messages;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Telemetry;
using Microsoft.EntityFrameworkCore;

namespace Cardinal.WebApp.Purchases;

/// <summary>
/// Decides what happens next. Each message moves a purchase from one state to another, and asks
/// somebody to do something. A message that doesn't fit the purchase's state is late, or a
/// duplicate, so we ignore it.
/// </summary>
public class PurchaseSaga(
	CardinalDbContext db,
	BusinessMetrics metrics,
	ILogger<PurchaseSaga> logger
) : IHandleMessages<PaymentConfirmed>,
		IHandleMessages<PaymentNotMade>,
		IHandleMessages<PolicyActivated>,
		IHandleMessages<PolicyActivationFailed>,
		IHandleMessages<PaymentRefunded> {

	public async Task Handle(PaymentConfirmed message, IMessageHandlerContext context) {
		var cancel = context.CancellationToken;
		var purchase = await FindAsync(
			message.PurchaseId,
			PurchaseState.AwaitingPayment,
			message,
			cancel
		);
		if (purchase is null) return;

		purchase.PaymentReference = message.PaymentReference;
		purchase.NextCheckAt = null;
		purchase.MoveTo(PurchaseState.Activating);
		var quote = purchase.Quote!;
		await context.Publish(new PolicyPaidFor(
			purchase.Id,
			quote.Insurer,
			quote.Reference!,
			message.PaymentReference
		));
		await db.SaveChangesAsync(cancel);
		metrics.PaymentReceived(quote.Insurer, quote.AnnualPremium!.Value);
	}

	public async Task Handle(PaymentNotMade message, IMessageHandlerContext context) {
		var cancel = context.CancellationToken;
		var purchase = await FindAsync(
			message.PurchaseId,
			PurchaseState.AwaitingPayment,
			message,
			cancel
		);
		if (purchase is null) return;

		purchase.NextCheckAt = null;
		purchase.MoveTo(PurchaseState.Cancelled);
		await db.SaveChangesAsync(cancel);
	}

	public async Task Handle(PolicyActivated message, IMessageHandlerContext context) {
		var cancel = context.CancellationToken;
		var purchase = await FindAsync(message.PurchaseId, PurchaseState.Activating, message, cancel);
		if (purchase is null) return;

		purchase.Quote!.PolicyNumber = message.PolicyNumber;
		purchase.MoveTo(PurchaseState.Completed);
		await SendEmailAsync(purchase, "Your car insurance policy", (body, quote, quoteRequest) => {
			body.AppendLine($"Your {quoteRequest.Make} {quoteRequest.Model}, {quoteRequest.Registration}"
				+ $", is insured with {quote.Insurer} from {quoteRequest.StartDate:d MMMM yyyy}.");
			body.AppendLine();
			body.AppendLine($"* Policy number: {quote.PolicyNumber}");
			body.AppendLine($"* You paid: £{quote.AnnualPremium:N2}");
			body.AppendLine($"* Payment reference: {purchase.PaymentReference}");
		}, context);
		await db.SaveChangesAsync(cancel);
		metrics.PolicySold(purchase.Quote.Insurer);
	}

	public async Task Handle(PolicyActivationFailed message, IMessageHandlerContext context) {
		var cancel = context.CancellationToken;
		var purchase = await FindAsync(message.PurchaseId, PurchaseState.Activating, message, cancel);
		if (purchase is null) return;

		purchase.MoveTo(PurchaseState.Refunding);
		await context.Send(new RefundPayment(purchase.Id, purchase.PaymentSessionId!));
		await db.SaveChangesAsync(cancel);
	}

	public async Task Handle(PaymentRefunded message, IMessageHandlerContext context) {
		var cancel = context.CancellationToken;
		var purchase = await FindAsync(message.PurchaseId, PurchaseState.Refunding, message, cancel);
		if (purchase is null) return;

		purchase.MoveTo(PurchaseState.Refunded);
		const string SUBJECT = "We couldn't set up your car insurance";
		await SendEmailAsync(purchase, SUBJECT, (body, quote, quoteRequest) => {
			body.AppendLine($"We're sorry. {quote.Insurer} couldn't set up the policy for your"
				+ $" {quoteRequest.Make} {quoteRequest.Model}, {quoteRequest.Registration}.");
			body.AppendLine();
			body.AppendLine($"YOU ARE NOT INSURED. We've refunded your £{quote.AnnualPremium:N2}.");
		}, context);
		await db.SaveChangesAsync(cancel);
		metrics.PaymentRefunded(purchase.Quote!.Insurer, purchase.Quote.AnnualPremium!.Value);
	}

	/// <summary>Finds a purchase, if it's in the state that this message is for.</summary>
	private async Task<Purchase?> FindAsync(
		Guid id,
		PurchaseState expected,
		IEvent message,
		CancellationToken cancel
	) {
		var purchase = await db.Purchases
			.Include(purchase => purchase.Quote!.QuoteRequest)
			.SingleOrDefaultAsync(purchase => purchase.Id == id, cancel);
		if (purchase?.State == expected) return purchase;
		logger.LogWarning(
			"Ignoring {Message}. The purchase is {State}, not {Expected}.",
			message,
			purchase?.State,
			expected
		);
		return null;
	}

	private Task SendEmailAsync(
		Purchase purchase,
		string subject,
		Action<StringBuilder, Quote, QuoteRequest> write,
		IMessageHandlerContext context
	) {
		var quoteRequest = purchase.Quote!.QuoteRequest!;
		var body = new StringBuilder();
		body.AppendLine($"Dear {quoteRequest.Title} {quoteRequest.LastName},");
		body.AppendLine();
		write(body, purchase.Quote, quoteRequest);
		body.AppendLine();
		body.AppendLine("Thank you for using Cardinal.");
		return context.Send(new SendEmail(quoteRequest.EmailAddress!, subject, body.ToString()));
	}
}