using System.Text;
using Cardinal.Messages;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Telemetry;
using Microsoft.EntityFrameworkCore;

namespace Cardinal.WebApp.Purchases;

/// <summary>
/// Saves what the saga has decided, so that our pages can show it, and tells the customer.
/// </summary>
public class UpdatePurchaseHandler(
	CardinalDbContext db,
	BusinessMetrics metrics
) : IHandleMessages<UpdatePurchase> {
	public async Task Handle(UpdatePurchase message, IMessageHandlerContext context) {
		var cancel = context.CancellationToken;
		// Two of these can arrive at once, or in the wrong order. A purchase never goes backwards.
		var purchase = (await db.LockPurchaseAsync(message.PurchaseId, cancel))!;
		if (message.State <= purchase.State) return;

		var quote = await db.Quotes
			.Include(quote => quote.QuoteRequest)
			.SingleAsync(quote => quote.Id == purchase.QuoteId, cancel);
		var isNewPayment =
			purchase.PaymentReference is null && message.PaymentReference is not null;
		purchase.State = message.State;
		purchase.PaymentReference = message.PaymentReference;
		quote.PolicyNumber = message.PolicyNumber;
		if (purchase.State == PurchaseState.Completed) await SendPolicyAsync(purchase, context);
		if (purchase.State == PurchaseState.Refunded) await SendApologyAsync(purchase, context);

		await db.SaveChangesAsync(cancel);

		var premium = quote.AnnualPremium!.Value;
		if (isNewPayment) metrics.PaymentReceived(quote.Insurer, premium);
		if (purchase.State == PurchaseState.Completed) metrics.PolicySold(quote.Insurer);
		if (purchase.State == PurchaseState.Refunded) metrics.PaymentRefunded(quote.Insurer, premium);
	}

	private static Task SendPolicyAsync(Purchase purchase, IMessageHandlerContext context)
		=> SendEmailAsync(purchase, "Your car insurance policy", (body, quote, quoteRequest) => {
			body.AppendLine(
				$"Your {quoteRequest.Make} {quoteRequest.Model}, {quoteRequest.Registration}"
				+ $", is insured with {quote.Insurer} from {quoteRequest.StartDate:d MMMM yyyy}.");
			body.AppendLine();
			body.AppendLine($"* Policy number: {quote.PolicyNumber}");
			body.AppendLine($"* You paid: £{quote.AnnualPremium:N2}");
			body.AppendLine($"* Payment reference: {purchase.PaymentReference}");
		}, context);

	private static Task SendApologyAsync(Purchase purchase, IMessageHandlerContext context) {
		const string SUBJECT = "We couldn't set up your car insurance";
		return SendEmailAsync(purchase, SUBJECT, (body, quote, quoteRequest) => {
			body.AppendLine($"We're sorry. {quote.Insurer} couldn't set up the policy for your"
				+ $" {quoteRequest.Make} {quoteRequest.Model}, {quoteRequest.Registration}.");
			body.AppendLine();
			body.AppendLine($"YOU ARE NOT INSURED. We've refunded your £{quote.AnnualPremium:N2}.");
		}, context);
	}

	private static Task SendEmailAsync(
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
