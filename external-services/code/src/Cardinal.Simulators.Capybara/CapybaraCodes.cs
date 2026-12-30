namespace Cardinal.Simulators.Capybara;

/// <summary>Capybara's codes: lower case words for licences and fuel, and numbered cover levels.</summary>
public static class CapybaraCodes {
	public static readonly string[] LicenceKinds = ["uk_full", "uk_full_automatic", "uk_provisional", "eu_full", "european_full", "international_full"];
	public static readonly string[] Fuels = ["petrol", "diesel", "hybrid", "electric", "other"];

	public const int COMPREHENSIVE = 1;
	public const int THIRD_PARTY_FIRE_AND_THEFT = 2;
	public const int THIRD_PARTY_ONLY = 3;

	public static readonly int[] CoverLevels = [COMPREHENSIVE, THIRD_PARTY_FIRE_AND_THEFT, THIRD_PARTY_ONLY];
}
