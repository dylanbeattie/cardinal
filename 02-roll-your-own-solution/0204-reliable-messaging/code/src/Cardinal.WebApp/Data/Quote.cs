using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Cardinal.WebApp.Data;

/// <summary>One insurer's answer: a price, a reason for saying no, or nothing at all.</summary>
[Index(nameof(QuoteRoundId), nameof(Insurer), IsUnique = true)]
public class Quote {
	public Guid Id { get; set; }
	public Guid QuoteRequestId { get; set; }
	public QuoteRequest? QuoteRequest { get; set; }

	public Guid QuoteRoundId { get; set; }
	public QuoteRound? QuoteRound { get; set; }

	public QuoteStatus Status { get; set; }

	[MaxLength(50)]
	public required string Insurer { get; set; }

	/// <summary>The insurer's own ID for this quote, if there is one.</summary>
	[MaxLength(100)]
	public string? Reference { get; set; }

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