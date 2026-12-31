using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Cardinal.WebApp.Data;

/// <summary>
/// One customer's attempt to buy a policy, from clicking the button to being insured. This is what
/// our pages show. The saga has its own memory.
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

	public bool IsFinished
		=> State is PurchaseState.Completed or PurchaseState.Cancelled or PurchaseState.Refunded;
}