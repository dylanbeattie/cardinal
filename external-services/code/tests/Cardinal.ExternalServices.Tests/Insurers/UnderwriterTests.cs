using Cardinal.Insurers.Underwriting;

namespace Cardinal.ExternalServices.Tests.Insurers;

public class UnderwriterTests {
	private static readonly Appetite appetite = new() { Name = "Test", BasePremium = 500m };

	public static Proposal Proposal(int age = 40, int noClaims = 5, int cc = 1598, decimal value = 8000m,
		CoverType cover = CoverType.Comprehensive, LicenceType licence = LicenceType.FullUk, int licenceYears = 20) {
		var start = new DateOnly(2027, 1, 1);
		return new() {
			Title = "Ms",
			FirstName = "Alex",
			LastName = "Example",
			DateOfBirth = start.AddYears(-age).AddDays(-10),
			LicenceType = licence,
			LicenceYears = licenceYears,
			NoClaimsYears = noClaims,
			Registration = "AB12CDE",
			Make = "FORD",
			Model = "FOCUS",
			Year = 2018,
			EngineCc = cc,
			Fuel = Fuel.Petrol,
			VehicleValue = value,
			Cover = cover,
			StartDate = start
		};
	}

	private static decimal Premium(Proposal proposal)
		=> Underwriter.Decide(proposal, appetite).ShouldBeOfType<Quoted>().AnnualPremium;

	[Fact]
	public void The_same_proposal_always_gets_the_same_price() {
		Premium(Proposal()).ShouldBe(Premium(Proposal()));
	}

	[Fact]
	public void Young_drivers_pay_more() {
		Premium(Proposal(age: 19, licenceYears: 1, noClaims: 0)).ShouldBeGreaterThan(Premium(Proposal(age: 45, licenceYears: 1, noClaims: 0)) * 2);
	}

	[Fact]
	public void A_no_claims_bonus_brings_the_price_down() {
		Premium(Proposal(noClaims: 5)).ShouldBeLessThan(Premium(Proposal(noClaims: 0)));
	}

	[Fact]
	public void Bigger_engines_cost_more() {
		Premium(Proposal(cc: 3500)).ShouldBeGreaterThan(Premium(Proposal(cc: 1000)));
	}

	public static TheoryData<int, int, int, decimal, decimal> Proposals => new() {
		{ 40, 5, 1598, 8000m, 500m },
		{ 19, 0, 1000, 1500m, 500m },
		{ 75, 9, 3500, 60000m, 500m },
		// So cheap that every cover hits the minimum premium.
		{ 50, 9, 1000, 500m, 10m }
	};

	[Theory]
	[MemberData(nameof(Proposals))]
	public void Less_cover_always_costs_less(int age, int noClaims, int cc, decimal value, decimal basePremium) {
		var insurer = appetite with { BasePremium = basePremium };
		decimal PremiumFor(CoverType cover)
			=> Underwriter.Decide(Proposal(age, noClaims, cc, value, cover), insurer).ShouldBeOfType<Quoted>().AnnualPremium;

		var comprehensive = PremiumFor(CoverType.Comprehensive);
		var fireAndTheft = PremiumFor(CoverType.ThirdPartyFireAndTheft);
		var thirdPartyOnly = PremiumFor(CoverType.ThirdPartyOnly);
		comprehensive.ShouldBeGreaterThan(fireAndTheft);
		fireAndTheft.ShouldBeGreaterThan(thirdPartyOnly);
	}

	[Fact]
	public void Nobody_under_17_is_insured() {
		Underwriter.Decide(Proposal(age: 16), appetite).ShouldBeOfType<Declined>().Code.ShouldBe("TOO_YOUNG");
	}

	[Fact]
	public void Decline_rules_are_checked_in_order() {
		var fussy = appetite with {
			DeclineRules = [
				new("FIRST", "First", p => p.VehicleValue > 5000m),
				new("SECOND", "Second", p => p.VehicleValue > 1000m)
			]
		};
		Underwriter.Decide(Proposal(value: 8000m), fussy).ShouldBeOfType<Declined>().Code.ShouldBe("FIRST");
	}

	[Fact]
	public void Premiums_never_go_below_the_minimum() {
		var cheap = appetite with { BasePremium = 1m };
		Premium(Proposal()).ShouldBeGreaterThanOrEqualTo(Underwriter.MINIMUM_PREMIUM);
		Underwriter.Decide(Proposal(), cheap).ShouldBeOfType<Quoted>().AnnualPremium.ShouldBe(Underwriter.MINIMUM_PREMIUM);
	}

	[Fact]
	public void Drivers_under_25_have_a_bigger_excess() {
		var young = Underwriter.Decide(Proposal(age: 22), appetite).ShouldBeOfType<Quoted>();
		var older = Underwriter.Decide(Proposal(age: 40), appetite).ShouldBeOfType<Quoted>();
		young.Excess.ShouldBe(older.Excess + 250m);
	}
}
