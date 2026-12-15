using Cardinal.Insurers.Underwriting;

namespace Cardinal.Insurers.Capybara;

/// <summary>Capybara's codes: lower case words for licences and fuel, and numbered cover levels.</summary>
public static class CapybaraCodes {
	public static readonly Dictionary<string, LicenceType> LicenceKinds = new(StringComparer.Ordinal) {
		["uk_full"] = LicenceType.FullUk,
		["uk_full_automatic"] = LicenceType.FullUkAutomatic,
		["uk_provisional"] = LicenceType.ProvisionalUk,
		["eu_full"] = LicenceType.FullEu,
		["european_full"] = LicenceType.FullEuropean,
		["international_full"] = LicenceType.FullInternational
	};

	public static readonly Dictionary<string, Fuel> Fuels = new(StringComparer.Ordinal) {
		["petrol"] = Fuel.Petrol,
		["diesel"] = Fuel.Diesel,
		["hybrid"] = Fuel.Hybrid,
		["electric"] = Fuel.Electric,
		["other"] = Fuel.Other
	};

	/// <summary>1 is comprehensive, 2 is third party, fire and theft, and 3 is third party only.</summary>
	public static readonly Dictionary<int, CoverType> CoverLevels = new() {
		[1] = CoverType.Comprehensive,
		[2] = CoverType.ThirdPartyFireAndTheft,
		[3] = CoverType.ThirdPartyOnly
	};

	public static readonly Appetite Appetite = new() {
		Name = "Capybara",
		BasePremium = 500m,
		YoungDriverLoading = 1.0m,
		OlderDriverLoading = 1.0m,
		MaximumNoClaimsDiscount = 0.55m,
		CompulsoryExcess = 200m,
		DeclineRules = [
			new("cover_not_offered", "Capybara doesn't offer third party only cover.", p => p.Cover == CoverType.ThirdPartyOnly),
			new("international_licence", "Capybara doesn't insure drivers with an international licence.", p => p.LicenceType == LicenceType.FullInternational),
			new("vehicle_too_old", "Capybara doesn't insure vehicles more than 20 years old.", p => p.VehicleAge > 20)
		]
	};
}
