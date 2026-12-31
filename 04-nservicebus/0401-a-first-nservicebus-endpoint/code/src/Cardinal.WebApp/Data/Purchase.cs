using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Cardinal.WebApp.Data;

/// <summary>
/// One customer's attempt to buy a policy, from clicking the button to being insured. This is the
/// saga's memory.
/// </summary>
[Index(nameof(QuoteId), nameof(Attempt), IsUnique = true)]
public class Purchase {
	public Guid Id { get; set; }
	public Guid QuoteId { get; set; }
	public Quote? Quote { get; set; }

	/// <summary>
	/// 1 the first time a customer tries to buy this quote, then 2 if that didn't work out.
	/// </summary>
	public int Attempt { get; set; }

	public PurchaseState State { get; set; }

	[MaxLength(100)]
	public string? PaymentSessionId { get; set; }

	[MaxLength(500)]
	public string? PaymentUrl { get; set; }

	[MaxLength(100)]
	public string? PaymentReference { get; set; }

	/// <summary>
	/// When to ask the payment service again, in case the customer has paid and we don't know. Null
	/// once we do.
	/// </summary>
	public DateTime? NextCheckAt { get; set; }

	/// <summary>
	/// Goes up with every change. If somebody else has changed this purchase since we read it, we
	/// can't save ours.
	/// </summary>
	[ConcurrencyCheck]
	public int Version { get; set; }

	public bool IsFinished
		=> State is PurchaseState.Completed or PurchaseState.Cancelled or PurchaseState.Refunded;

	public void MoveTo(PurchaseState state) {
		State = state;
		Version++;
	}
}