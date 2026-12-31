using NServiceBus;

namespace Cardinal.Messages;

public record VehicleValued(Guid QuoteRequestId, int EstimatedValue) : IEvent;
