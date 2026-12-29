namespace Cardinal.WebApp.Background;

/// <summary>
/// A message asking the VehicleLookupWorker to look up the car for a quote request.
/// </summary>
public record VehicleLookupRequest(Guid QuoteRequestId);