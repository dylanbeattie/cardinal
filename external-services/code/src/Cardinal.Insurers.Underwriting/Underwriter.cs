using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Cardinal.Insurers.Underwriting;

public abstract record Decision;

public sealed record Quoted(decimal AnnualPremium, decimal Excess) : Decision;

public sealed record Declined(string Code, string Reason) : Decision;

/// <summary>
/// Prices a proposal, or declines it. It's a plausible caricature of motor insurance pricing, not a
/// real one, and it's deterministic: the same proposal to the same insurer always gets the same price.
/// </summary>
public static class Underwriter {
	/// <summary>The least a comprehensive policy costs. Less cover has a lower minimum, in proportion.</summary>
	public const decimal MINIMUM_PREMIUM = 150m;

	private static readonly DeclineRule tooYoung = new("TOO_YOUNG", "Drivers must be at least 17.", p => p.DriverAge < 17);

	public static Decision Decide(Proposal proposal, Appetite appetite) {
		var decline = appetite.DeclineRules.Prepend(tooYoung).FirstOrDefault(rule => rule.Applies(proposal));
		if (decline is not null) return new Declined(decline.Code, decline.Reason);

		// The cover factor applies after the minimum, so less cover is always cheaper, even at the minimum.
		var premium = appetite.BasePremium
			* AgeFactor(proposal.DriverAge, appetite)
			* LicenceYearsFactor(proposal.LicenceYears)
			* LicenceTypeFactor(proposal.LicenceType)
			* EngineFactor(proposal.EngineCc, proposal.Fuel)
			* ValueFactor(proposal.VehicleValue)
			* VehicleAgeFactor(proposal.VehicleAge)
			* (1 - NoClaimsDiscount(proposal.NoClaimsYears, appetite))
			* Variation(proposal, appetite);
		premium = Math.Round(Math.Max(MINIMUM_PREMIUM, premium) * CoverFactor(proposal.Cover), 2);

		var excess = appetite.CompulsoryExcess + (proposal.DriverAge < 25 ? 250m : 0m);
		return new Quoted(premium, excess);
	}

	private static decimal AgeFactor(int age, Appetite appetite) {
		var factor = age switch {
			< 21 => 2.6m,
			< 25 => 1.9m,
			< 30 => 1.3m,
			< 70 => 1.0m,
			< 80 => 1.2m,
			_ => 1.5m
		};
		var loading = age < 30 ? appetite.YoungDriverLoading : age >= 70 ? appetite.OlderDriverLoading : 1m;
		return 1 + (factor - 1) * loading;
	}

	private static decimal LicenceYearsFactor(int years) => years switch {
		< 1 => 1.5m,
		< 2 => 1.3m,
		< 3 => 1.2m,
		< 5 => 1.1m,
		_ => 1.0m
	};

	private static decimal LicenceTypeFactor(LicenceType type) => type switch {
		LicenceType.ProvisionalUk => 1.6m,
		LicenceType.FullInternational => 1.4m,
		LicenceType.FullEu or LicenceType.FullEuropean => 1.15m,
		_ => 1.0m
	};

	// Less cover always costs less: comprehensive is dearest, third party only cheapest.
	private static decimal CoverFactor(CoverType cover) => cover switch {
		CoverType.Comprehensive => 1.0m,
		CoverType.ThirdPartyFireAndTheft => 0.85m,
		_ => 0.7m
	};

	private static decimal EngineFactor(int cc, Fuel fuel) {
		// Electric cars have no engine size, but cost more to repair.
		if (fuel == Fuel.Electric) return 1.15m;
		return cc switch {
			< 1200 => 0.9m,
			< 1600 => 1.0m,
			< 2000 => 1.15m,
			< 3000 => 1.4m,
			_ => 1.9m
		};
	}

	private static decimal ValueFactor(decimal value) => 1 + Math.Min(value, 250_000m) / 40_000m;

	private static decimal VehicleAgeFactor(int age) => age > 15 ? 1.1m : 1.0m;

	private static decimal NoClaimsDiscount(int years, Appetite appetite) {
		var discount = years switch {
			<= 0 => 0m,
			1 => 0.25m,
			2 => 0.35m,
			3 => 0.45m,
			4 => 0.55m,
			_ => 0.6m
		};
		return Math.Min(discount, appetite.MaximumNoClaimsDiscount);
	}

	/// <summary>
	/// Up to 8% either way, from a hash of the insurer and the proposal, so each insurer's prices differ a
	/// little from the others' in a way that's the same every time. The cover isn't part of the hash, so it
	/// can't make less cover cost more.
	/// </summary>
	private static decimal Variation(Proposal proposal, Appetite appetite) {
		var seed = $"{appetite.Name}|{proposal.Registration}|{proposal.DateOfBirth:O}";
		var hash = SHA256.HashData(Encoding.UTF8.GetBytes(seed));
		var fraction = BinaryPrimitives.ReadUInt32LittleEndian(hash) / (decimal) uint.MaxValue;
		return 0.92m + fraction * 0.16m;
	}
}
