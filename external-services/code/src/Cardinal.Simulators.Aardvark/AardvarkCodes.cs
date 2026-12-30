namespace Cardinal.Simulators.Aardvark;

/// <summary>Aardvark's codes: upper case, with underscores.</summary>
public static class AardvarkCodes {
	public const string FULL_UK = "FULL_UK";
	public const string FULL_UK_AUTOMATIC = "FULL_UK_AUTOMATIC";
	public const string PROVISIONAL_UK = "PROVISIONAL_UK";
	public const string FULL_EU = "FULL_EU";
	public const string FULL_EUROPEAN = "FULL_EUROPEAN";
	public const string FULL_INTERNATIONAL = "FULL_INTERNATIONAL";

	public const string PETROL = "PETROL";
	public const string DIESEL = "DIESEL";
	public const string HYBRID = "HYBRID";
	public const string ELECTRIC = "ELECTRIC";
	public const string OTHER = "OTHER";

	public const string COMPREHENSIVE = "COMPREHENSIVE";
	public const string THIRD_PARTY_FIRE_AND_THEFT = "THIRD_PARTY_FIRE_AND_THEFT";
	public const string THIRD_PARTY_ONLY = "THIRD_PARTY_ONLY";

	public static readonly string[] LicenceTypes = [FULL_UK, FULL_UK_AUTOMATIC, PROVISIONAL_UK, FULL_EU, FULL_EUROPEAN, FULL_INTERNATIONAL];
	public static readonly string[] FuelTypes = [PETROL, DIESEL, HYBRID, ELECTRIC, OTHER];
	public static readonly string[] CoverTypes = [COMPREHENSIVE, THIRD_PARTY_FIRE_AND_THEFT, THIRD_PARTY_ONLY];

	// Why Aardvark declines a quote.
	public const string TOO_YOUNG = "TOO_YOUNG";
	public const string PROVISIONAL_LICENCE = "PROVISIONAL_LICENCE";
	public const string VEHICLE_VALUE = "VEHICLE_VALUE";
}
