using Cardinal.Simulators.Capybara;

namespace Cardinal.ExternalServices.Tests.Insurers;

public class CapybaraPricingTests {
	private static readonly DateOnly start = new(2027, 1, 1);

	private static CapybaraRisk Risk(int age = 40, int noClaims = 5, int cc = 1598, long valueMinor = 800_000, int cover = CapybaraCodes.COMPREHENSIVE,
		string licence = "uk_full", int licenceMonths = 240, int year = 2018) => new() {
		BirthDate = start.AddYears(-age).AddDays(-10),
		LicenceKind = licence,
		LicenceHeldMonths = licenceMonths,
		NoClaimsYears = noClaims,
		RegistrationMark = "AB12CDE",
		YearOfManufacture = year,
		EngineCapacityCc = cc,
		Fuel = "petrol",
		ValueMinor = valueMinor,
		CoverLevel = cover,
		StartsOn = start
	};

	private static Priced Price(CapybaraRisk risk) => CapybaraPricing.Price(risk).ShouldBeOfType<Priced>();

	private static long Premium(CapybaraRisk risk) => Price(risk).PremiumMinor;

	[Fact]
	public void The_same_risk_always_gets_the_same_price() {
		Premium(Risk()).ShouldBe(Premium(Risk()));
	}

	[Fact]
	public void Young_drivers_pay_more() {
		Premium(Risk(age: 19, licenceMonths: 12, noClaims: 0)).ShouldBeGreaterThan(Premium(Risk(age: 45, licenceMonths: 12, noClaims: 0)) * 2);
	}

	[Fact]
	public void A_no_claims_bonus_brings_the_price_down() {
		Premium(Risk(noClaims: 5)).ShouldBeLessThan(Premium(Risk(noClaims: 0)));
	}

	[Fact]
	public void Bigger_engines_cost_more() {
		Premium(Risk(cc: 3500)).ShouldBeGreaterThan(Premium(Risk(cc: 1000)));
	}

	[Theory]
	[InlineData(40, 5, 1598, 800_000)]
	[InlineData(19, 0, 1000, 150_000)]
	[InlineData(75, 9, 3500, 6_000_000)]
	[InlineData(50, 9, 1000, 50_000)] // the cheapest risk there is
	public void Less_cover_always_costs_less(int age, int noClaims, int cc, long valueMinor) {
		var comprehensive = Premium(Risk(age, noClaims, cc, valueMinor, CapybaraCodes.COMPREHENSIVE));
		var fireAndTheft = Premium(Risk(age, noClaims, cc, valueMinor, CapybaraCodes.THIRD_PARTY_FIRE_AND_THEFT));
		comprehensive.ShouldBeGreaterThan(fireAndTheft);
	}

	[Fact]
	public void The_cheapest_risk_costs_at_least_the_minimum() {
		Premium(Risk(age: 50, noClaims: 9, cc: 1000, valueMinor: 50_000)).ShouldBeGreaterThanOrEqualTo(CapybaraPricing.MINIMUM_PREMIUM_MINOR);
	}

	[Theory]
	[InlineData(16, CapybaraCodes.COMPREHENSIVE, "uk_full", 2018, "too_young")]
	[InlineData(40, CapybaraCodes.THIRD_PARTY_ONLY, "uk_full", 2018, "cover_not_offered")]
	[InlineData(40, CapybaraCodes.COMPREHENSIVE, "international_full", 2018, "international_licence")]
	[InlineData(40, CapybaraCodes.COMPREHENSIVE, "uk_full", 2001, "vehicle_too_old")]
	public void Some_risks_are_declined(int age, int cover, string licence, int year, string code) {
		CapybaraPricing.Price(Risk(age: age, cover: cover, licence: licence, year: year)).ShouldBeOfType<Unpriced>().Code.ShouldBe(code);
	}

	[Fact]
	public void Drivers_under_25_have_a_bigger_excess() {
		Price(Risk(age: 22)).ExcessMinor.ShouldBe(Price(Risk(age: 40)).ExcessMinor + CapybaraPricing.YOUNG_DRIVER_EXCESS_MINOR);
	}
}
