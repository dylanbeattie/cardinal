using Cardinal.Messages;

namespace Cardinal.WebApp.Quotes;

// Only the web app sends and handles these.

/// <summary>Starts a round of quotes.</summary>
public record GetQuotes(QuoteRequested Details, int InsurersAsked) : ICommand;

/// <summary>Everybody has answered, or we've stopped waiting. Tells the customer.</summary>
public record CompleteRound(Guid RoundId) : ICommand;