namespace Cardinal.WebApp.Handlers;

// We send these to ourselves, so they don't belong in Cardinal.Messages.

public record StopWaitingForVehicle(Guid QuoteRequestId) : ICommand;

public record StopWaitingForValuation(Guid QuoteRequestId) : ICommand;