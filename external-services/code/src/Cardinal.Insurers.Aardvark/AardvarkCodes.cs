using Cardinal.Insurers.Underwriting;

namespace Cardinal.Insurers.Aardvark;

/// <summary>Aardvark's codes for licences, fuel and cover: upper case, with underscores.</summary>
public static class AardvarkCodes {
	public static readonly Dictionary<string, LicenceType> LicenceTypes = new(StringComparer.Ordinal) {
		["FULL_UK"] = LicenceType.FullUk,
		["FULL_UK_AUTOMATIC"] = LicenceType.FullUkAutomatic,
		["PROVISIONAL_UK"] = LicenceType.ProvisionalUk,
		["FULL_EU"] = LicenceType.FullEu,
		["FULL_EUROPEAN"] = LicenceType.FullEuropean,
		["FULL_INTERNATIONAL"] = LicenceType.FullInternational
	};

	public static readonly Dictionary<string, Fuel> FuelTypes = new(StringComparer.Ordinal) {
		["PETROL"] = Fuel.Petrol,
		["DIESEL"] = Fuel.Diesel,
		["HYBRID"] = Fuel.Hybrid,
		["ELECTRIC"] = Fuel.Electric,
		["OTHER"] = Fuel.Other
	};

	public static readonly Dictionary<string, CoverType> CoverTypes = new(StringComparer.Ordinal) {
		["COMPREHENSIVE"] = CoverType.Comprehensive,
		["THIRD_PARTY_FIRE_AND_THEFT"] = CoverType.ThirdPartyFireAndTheft,
		["THIRD_PARTY_ONLY"] = CoverType.ThirdPartyOnly
	};

	public static readonly Appetite Appetite = new() {
		Name = "Aardvark",
		BasePremium = 520m,
		YoungDriverLoading = 1.2m,
		OlderDriverLoading = 0.6m,
		CompulsoryExcess = 250m,
		DeclineRules = [
			new("PROVISIONAL_LICENCE", "Aardvark doesn't insure drivers with a provisional licence.", p => p.LicenceType == LicenceType.ProvisionalUk),
			new("VEHICLE_VALUE", "Aardvark doesn't insure vehicles worth more than £75,000.", p => p.VehicleValue > 75_000m)
		]
	};
}
