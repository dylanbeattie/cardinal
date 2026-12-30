namespace Cardinal.VehicleInformationService.Registrations;

/// <summary>Why a registration number was rejected.</summary>
/// <param name="IsValidFormat">
/// True if it's in a real UK format, but no vehicle can have it, such as a plate from the future.
/// </param>
/// <param name="Detail">The reason, in words.</param>
public sealed record RegistrationProblem(bool IsValidFormat, string Detail);
