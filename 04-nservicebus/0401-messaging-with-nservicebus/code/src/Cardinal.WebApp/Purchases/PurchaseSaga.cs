using System.Text;
using Cardinal.Messages;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Messaging;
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
	IConfiguration configuration,
	BusinessMetrics metrics,
	ILogger<PurchaseSaga> logger
) : IHandleMessages<PaymentConfirmed>,
		IHandleMessages<PaymentNotMade>,
		IHandleMessages<PolicyActivated>,
		IHandleMessages<StopWaitingForPolicy>,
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
		var activateWithin = configuration.GetValue("Policies:ActivateWithinSeconds", 30);
		await context.Publish(new PolicyPaidFor(
			purchase.Id,
			quote.Insurer,
			quote.Reference!,
			message.PaymentReference,
			DateTimeOffset.UtcNow.AddSeconds(activateWithin)
		));
		var refundAfter = configuration.GetValue("Policies:RefundAfterSeconds", 45);
		await context.Send(new StopWaitingForPolicy(purchase.Id), Deadline.In(refundAfter));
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
		await SendEmailAsync(purchase, "Your car insurance policy", (body, quote, request) => {
			body.AppendLine($"Your {request.Make} {request.Model}, {request.Registration}, is insured"
				+ $" with {quote.Insurer} from {request.StartDate:d MMMM yyyy}.");
			body.AppendLine();
			body.AppendLine($"* Policy number: {quote.PolicyNumber}");
			body.AppendLine($"* You paid: £{quote.AnnualPremium:N2}");
			body.AppendLine($"* Payment reference: {purchase.PaymentReference}");
		}, context);
		await db.SaveChangesAsync(cancel);
		metrics.PolicySold(purchase.Quote.Insurer);
	}

	/// <summary>We've taken their money, and they're not insured. Give it back.</summary>
	public async Task Handle(StopWaitingForPolicy message, IMessageHandlerContext context) {
		var cancel = context.CancellationToken;
		var purchase = await db.Purchases.FindAsync([message.PurchaseId], cancel);
		if (purchase is not { State: PurchaseState.Activating }) return;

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
		await SendEmailAsync(purchase, SUBJECT, (body, quote, request) => {
			body.AppendLine($"We're sorry. {quote.Insurer} couldn't set up the policy for your"
				+ $" {request.Make} {request.Model}, {request.Registration}.");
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
		IMessage message,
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
		var request = purchase.Quote!.QuoteRequest!;
		var body = new StringBuilder();
		body.AppendLine($"Dear {request.Title} {request.LastName},");
		body.AppendLine();
		write(body, purchase.Quote, request);
		body.AppendLine();
		body.AppendLine("Thank you for using Cardinal.");
		return context.Send(new SendEmail(request.EmailAddress!, subject, body.ToString()));
	}
}