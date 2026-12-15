namespace Cardinal.PaymentService;

/// <summary>
/// A request to take a payment. The amount is in pence. The customer comes back to successUrl or
/// cancelUrl, with ?session_id= added; callbackUrl, if there is one, is told when the session is paid.
/// </summary>
public sealed record CreateSessionRequest(
	long? Amount,
	string? Currency,
	string? Description,
	string? Reference,
	string? SuccessUrl,
	string? CancelUrl,
	string? CallbackUrl
);

public sealed record SessionResponse {
	public required string Id { get; init; }

	/// <summary>open, paid, cancelled, expired or refunded.</summary>
	public required string Status { get; init; }

	public required long Amount { get; init; }
	public required string Currency { get; init; }
	public required string Description { get; init; }
	public string? Reference { get; init; }

	/// <summary>Where to send the customer to pay.</summary>
	public required string PaymentUrl { get; init; }

	/// <summary>The payment's own reference, once it's paid: give it to whoever needs proof of payment.</summary>
	public string? PaymentReference { get; init; }

	public required DateTimeOffset CreatedAt { get; init; }
	public required DateTimeOffset ExpiresAt { get; init; }
	public DateTimeOffset? PaidAt { get; init; }
	public DateTimeOffset? RefundedAt { get; init; }
}

/// <summary>What the callback URL receives.</summary>
public sealed record PaymentEvent(string Type, SessionResponse Session);
