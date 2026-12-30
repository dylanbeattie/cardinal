using Cardinal.Simulators.Bullfrog;

namespace Cardinal.ExternalServices.Tests.Insurers;

public class BullfrogRaterTests {
	private static readonly DateOnly start = new(2027, 1, 1);

	private static BullfrogRisk Risk(int age = 40, int ncd = 5, int cc = 1598, int value = 8000, string cover = "C", string licence = "F", int licenceYears = 20) => new() {
		DateOfBirth = start.AddYears(-age).AddDays(-10),
		LicenceCode = licence,
		LicenceYears = licenceYears,
		Ncd = ncd,
		RegNo = "AB12CDE",
		Year = 2018,
		Cc = cc,
		FuelCode = "P",
		ValuePounds = value,
		CoverCode = cover,
		StartDate = start
	};

	private static Offered Offer(BullfrogRisk risk) => BullfrogRater.Rate(risk).ShouldBeOfType<Offered>();

	private static long Premium(BullfrogRisk risk) => Offer(risk).PremiumPence;

	[Fact]
	public void The_same_risk_always_gets_the_same_price() {
		Premium(Risk()).ShouldBe(Premium(Risk()));
	}

	[Fact]
	public void Young_drivers_pay_more() {
		Premium(Risk(age: 22, licenceYears: 1, ncd: 0)).ShouldBeGreaterThan(Premium(Risk(age: 45, licenceYears: 1, ncd: 0)));
	}

	[Fact]
	public void A_no_claims_discount_brings_the_price_down() {
		Premium(Risk(ncd: 5)).ShouldBeLessThan(Premium(Risk(ncd: 0)));
	}

	[Fact]
	public void Bigger_engines_cost_more() {
		Premium(Risk(cc: 2500)).ShouldBeGreaterThan(Premium(Risk(cc: 1000)));
	}

	[Theory]
	[InlineData(40, 5, 1598, 8000)]
	[InlineData(22, 0, 1000, 1500)]
	[InlineData(75, 9, 2900, 60000)]
	[InlineData(50, 9, 1000, 500)] // the cheapest risk there is
	public void Less_cover_always_costs_less(int age, int ncd, int cc, int value) {
		var comprehensive = Premium(Risk(age, ncd, cc, value, "C"));
		var fireAndTheft = Premium(Risk(age, ncd, cc, value, "TPFT"));
		var thirdPartyOnly = Premium(Risk(age, ncd, cc, value, "TPO"));
		comprehensive.ShouldBeGreaterThan(fireAndTheft);
		fireAndTheft.ShouldBeGreaterThan(thirdPartyOnly);
	}

	[Fact]
	public void The_cheapest_risk_costs_at_least_the_minimum() {
		Premium(Risk(age: 50, ncd: 9, cc: 1000, value: 500)).ShouldBeGreaterThanOrEqualTo(BullfrogRater.MINIMUM_PENCE);
	}

	[Theory]
	[InlineData(16, 1598, BullfrogCodes.UNDER_21)]
	[InlineData(20, 1598, BullfrogCodes.UNDER_21)]
	[InlineData(40, 3000, BullfrogCodes.ENGINE_TOO_BIG)]
	public void Some_risks_are_declined(int age, int cc, string code) {
		BullfrogRater.Rate(Risk(age: age, cc: cc)).ShouldBeOfType<Refused>().DeclineCode.ShouldBe(code);
	}

	[Fact]
	public void Drivers_under_25_have_a_bigger_excess() {
		Offer(Risk(age: 22)).ExcessPence.ShouldBe(Offer(Risk(age: 40)).ExcessPence + BullfrogRater.YOUNG_DRIVER_EXCESS_PENCE);
	}
}
