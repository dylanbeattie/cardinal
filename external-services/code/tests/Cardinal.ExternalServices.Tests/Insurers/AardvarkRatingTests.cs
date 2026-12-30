using Cardinal.Simulators.Aardvark;

namespace Cardinal.ExternalServices.Tests.Insurers;

public class AardvarkRatingTests {
	private static readonly DateOnly start = new(2027, 1, 1);

	private static AardvarkRisk Risk(int age = 40, int noClaims = 5, decimal litres = 1.6m, decimal value = 8000m,
		string cover = AardvarkCodes.COMPREHENSIVE, string licence = AardvarkCodes.FULL_UK, int licenceYears = 20) => new() {
		DateOfBirth = start.AddYears(-age).AddDays(-10),
		LicenceType = licence,
		LicenceHeldYears = licenceYears,
		NoClaimsBonusYears = noClaims,
		Registration = "AB12CDE",
		YearOfManufacture = 2018,
		EngineSizeLitres = litres,
		FuelType = AardvarkCodes.PETROL,
		Value = value,
		CoverType = cover,
		StartDate = start
	};

	private static Accepted Accept(AardvarkRisk risk) => AardvarkRating.Rate(risk).ShouldBeOfType<Accepted>();

	private static decimal Premium(AardvarkRisk risk) => Accept(risk).AnnualPremium;

	[Fact]
	public void The_same_risk_always_gets_the_same_price() {
		Premium(Risk()).ShouldBe(Premium(Risk()));
	}

	[Fact]
	public void Young_drivers_pay_more() {
		Premium(Risk(age: 19, licenceYears: 1, noClaims: 0)).ShouldBeGreaterThan(Premium(Risk(age: 45, licenceYears: 1, noClaims: 0)) * 2);
	}

	[Fact]
	public void A_no_claims_bonus_brings_the_price_down() {
		Premium(Risk(noClaims: 5)).ShouldBeLessThan(Premium(Risk(noClaims: 0)));
	}

	[Fact]
	public void Bigger_engines_cost_more() {
		Premium(Risk(litres: 3.5m)).ShouldBeGreaterThan(Premium(Risk(litres: 1.0m)));
	}

	[Theory]
	[InlineData(40, 5, 1.6, 8000)]
	[InlineData(19, 0, 1.0, 1500)]
	[InlineData(75, 9, 3.5, 60000)]
	[InlineData(50, 9, 1.0, 500)] // the cheapest risk there is
	public void Less_cover_always_costs_less(int age, int noClaims, decimal litres, decimal value) {
		var comprehensive = Premium(Risk(age, noClaims, litres, value, AardvarkCodes.COMPREHENSIVE));
		var fireAndTheft = Premium(Risk(age, noClaims, litres, value, AardvarkCodes.THIRD_PARTY_FIRE_AND_THEFT));
		var thirdPartyOnly = Premium(Risk(age, noClaims, litres, value, AardvarkCodes.THIRD_PARTY_ONLY));
		comprehensive.ShouldBeGreaterThan(fireAndTheft);
		fireAndTheft.ShouldBeGreaterThan(thirdPartyOnly);
	}

	[Fact]
	public void The_cheapest_risk_costs_at_least_the_minimum() {
		Premium(Risk(age: 50, noClaims: 9, litres: 1.0m, value: 500m)).ShouldBeGreaterThanOrEqualTo(AardvarkRating.MINIMUM_PREMIUM);
	}

	[Theory]
	[InlineData(16, AardvarkCodes.FULL_UK, 8000, AardvarkCodes.TOO_YOUNG)]
	[InlineData(40, AardvarkCodes.PROVISIONAL_UK, 8000, AardvarkCodes.PROVISIONAL_LICENCE)]
	[InlineData(40, AardvarkCodes.FULL_UK, 90000, AardvarkCodes.VEHICLE_VALUE)]
	public void Some_risks_are_declined(int age, string licence, decimal value, string code) {
		AardvarkRating.Rate(Risk(age: age, licence: licence, value: value)).ShouldBeOfType<Rejected>().Code.ShouldBe(code);
	}

	[Fact]
	public void Drivers_under_25_have_a_bigger_excess() {
		Accept(Risk(age: 22)).CompulsoryExcess.ShouldBe(Accept(Risk(age: 40)).CompulsoryExcess + AardvarkRating.YOUNG_DRIVER_EXCESS);
	}
}
