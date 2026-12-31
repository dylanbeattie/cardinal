using NServiceBus;

namespace Cardinal.Messages;

/// <summary>Asks the payment service whether the customer has paid.</summary>
public record CheckPayment(Guid PurchaseId, string SessionId) : ICommand;

public record PaymentConfirmed(Guid PurchaseId, string PaymentReference) : IEvent;

/// <summary>
/// The customer cancelled, or ran out of time. They can't pay now, even if they want to.
/// </summary>
public record PaymentNotMade(Guid PurchaseId) : IEvent;

/// <summary>The customer has paid, so their insurer needs to activate the policy.</summary>
/// <param name="QuoteReference">The insurer's own ID for the quote.</param>
/// <param name="ActivateBefore">
/// After this, it's too late. We might be giving the customer their money back.
/// </param>
public record PolicyPaidFor(
	Guid PurchaseId,
	string Insurer,
	string QuoteReference,
	string PaymentReference,
	DateTimeOffset ActivateBefore
) : IEvent;

public record PolicyActivated(Guid PurchaseId, string PolicyNumber) : IEvent;

/// <summary>Gives the customer their money back.</summary>
public record RefundPayment(Guid PurchaseId, string SessionId) : ICommand;

public record PaymentRefunded(Guid PurchaseId) : IEvent;