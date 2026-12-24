namespace Cardinal.WebApp.Messaging;

// We send these to ourselves, so they don't belong in Cardinal.Messages.

public record StopWaitingForVehicle(Guid QuoteRequestId) : ICommand;

public record StopWaitingForValuation(Guid QuoteRequestId) : ICommand;

public record StopWaitingForQuotes(Guid RoundId) : ICommand;

public record StopWaitingForPolicy(Guid PurchaseId) : ICommand;