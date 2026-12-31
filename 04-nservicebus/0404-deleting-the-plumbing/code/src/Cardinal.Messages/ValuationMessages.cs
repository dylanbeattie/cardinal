using NServiceBus;

namespace Cardinal.Messages;

public record VehicleValued(Guid QuoteRequestId, int EstimatedValue) : IEvent;

/// <summary>We tried several times, and never got a value.</summary>
public record VehicleValuationFailed(Guid QuoteRequestId) : IEvent;
