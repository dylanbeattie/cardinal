using NServiceBus;

namespace Cardinal.Messages;

public record LookupVehicle(Guid QuoteRequestId, string Registration) : ICommand;

public record VehicleFound(
	Guid QuoteRequestId,
	string Registration,
	string Make,
	string Model,
	string Colour,
	FuelType FuelType,
	string BodyType,
	string Transmission,
	int YearOfManufacture,
	int? EngineSizeInCc
) : IEvent;

/// <summary>The Vehicle Information Service says there's no such registration number.</summary>
public record VehicleNotRecognised(Guid QuoteRequestId) : IEvent;

/// <summary>We tried several times, and never got an answer.</summary>
public record VehicleLookupFailed(Guid QuoteRequestId) : IEvent;
