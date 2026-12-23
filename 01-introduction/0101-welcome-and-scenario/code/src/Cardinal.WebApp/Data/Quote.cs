using System.ComponentModel.DataAnnotations;

namespace Cardinal.WebApp.Data;

/// <summary>One insurer's answer to a quote request: a price, or a reason for saying no.</summary>
public class Quote {
	public Guid Id { get; set; }
	public Guid QuoteRequestId { get; set; }
	public QuoteRequest? QuoteRequest { get; set; }

	[MaxLength(50)]
	public required string Insurer { get; set; }

	/// <summary>The insurer's own ID for this quote.</summary>
	[MaxLength(100)]
	public required string Reference { get; set; }

	public decimal? AnnualPremium { get; set; }
	public decimal? Excess { get; set; }

	[MaxLength(500)]
	public string? DeclineReason { get; set; }

	[MaxLength(100)]
	public string? PaymentSessionId { get; set; }

	[MaxLength(100)]
	public string? PaymentReference { get; set; }

	[MaxLength(100)]
	public string? PolicyNumber { get; set; }
}