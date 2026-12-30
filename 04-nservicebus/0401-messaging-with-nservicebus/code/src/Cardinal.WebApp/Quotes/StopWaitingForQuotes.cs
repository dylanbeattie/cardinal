namespace Cardinal.WebApp.Quotes;

/// <summary>
/// We send this to ourselves, and it arrives at the deadline, so it doesn't belong in
/// Cardinal.Messages.
/// </summary>
public record StopWaitingForQuotes(Guid RoundId) : ICommand;