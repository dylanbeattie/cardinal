using System.ComponentModel.DataAnnotations.Schema;

namespace Cardinal.WebApp.Data;

/// <summary>
/// One time we asked the insurers for quotes. If the customer changes their cover, that's a new
/// round.
/// </summary>
public class QuoteRound {
	public Guid Id { get; set; }
	public Guid QuoteRequestId { get; set; }
	public QuoteRequest? QuoteRequest { get; set; }

	public DateTime StartedAt { get; set; }

	/// <summary>How many insurers we've asked, so how many answers we're expecting.</summary>
	public int InsurersAsked { get; set; }

	/// <summary>When we'll stop waiting, and send the customer whatever we've got.</summary>
	public DateTime Deadline { get; set; }

	/// <summary>When we stopped waiting. Null if we haven't.</summary>
	public DateTime? CompletedAt { get; set; }

	public List<Quote> Quotes { get; set; } = [];

	[NotMapped]
	public int StillWaitingFor => CompletedAt is null ? InsurersAsked - Quotes.Count : 0;
}