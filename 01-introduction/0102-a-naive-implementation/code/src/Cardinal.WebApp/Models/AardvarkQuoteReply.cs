namespace Cardinal.WebApp.Models;

public record AardvarkQuoteReply(
	string QuoteId,
	decimal? AnnualPremium,
	decimal? CompulsoryExcess,
	string? DeclineReason
);