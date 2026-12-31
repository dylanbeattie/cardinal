using Cardinal.WebApp.Data;

namespace Cardinal.WebApp.Purchases;

// Only the web app sends and handles these.

/// <summary>The customer has gone to the payment page.</summary>
/// <param name="SessionId">The payment service's ID for this payment.</param>
/// <param name="QuoteReference">The insurer's own ID for the quote.</param>
public record StartPurchase(
	Guid PurchaseId,
	string SessionId,
	string Insurer,
	string QuoteReference
) : ICommand;

/// <summary>Tells the customer how far their purchase has got.</summary>
public record UpdatePurchase(
	Guid PurchaseId,
	PurchaseState State,
	string? PaymentReference,
	string? PolicyNumber
) : ICommand;