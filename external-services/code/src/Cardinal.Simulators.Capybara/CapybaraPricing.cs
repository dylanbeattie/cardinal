using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Cardinal.Simulators.Capybara;

public abstract record PricingResult;

public sealed record Priced(long PremiumMinor, long ExcessMinor) : PricingResult;

public sealed record Unpriced(string Code, string Message) : PricingResult;

/// <summary>
/// Capybara's pricing, in minor units (pence). A base premium, with a list of loadings and discounts, each
/// a percentage applied in turn. It's deterministic: the same risk always gets the same price.
/// </summary>
public static class CapybaraPricing {
	public const long BASE_PREMIUM_MINOR = 50_000;

	/// <summary>The least comprehensive cover costs. Less cover has a lower minimum, in proportion.</summary>
	public const long MINIMUM_PREMIUM_MINOR = 15_000;

	public const long EXCESS_MINOR = 20_000;

	/// <summary>Added to the excess for drivers under 25.</summary>
	public const long YOUNG_DRIVER_EXCESS_MINOR = 25_000;

	public const int MAXIMUM_VEHICLE_AGE = 20;

	public static PricingResult Price(CapybaraRisk risk) {
		if (risk.AgeOnStart < 17) return new Unpriced("too_young", "Drivers must be at least 17.");
		if (risk.CoverLevel == CapybaraCodes.THIRD_PARTY_ONLY) return new Unpriced("cover_not_offered", "Capybara doesn't offer third party only cover.");
		if (risk.LicenceKind == "international_full") return new Unpriced("international_licence", "Capybara doesn't insure drivers with an international licence.");
		if (risk.VehicleAgeOnStart > MAXIMUM_VEHICLE_AGE) return new Unpriced("vehicle_too_old", $"Capybara doesn't insure vehicles more than {MAXIMUM_VEHICLE_AGE} years old.");

		decimal premium = BASE_PREMIUM_MINOR;
		foreach (var adjustment in Adjustments(risk)) premium *= 1 + adjustment;
		// The cover level applies after the minimum, so less cover always costs less, even at the minimum.
		premium = Math.Max(MINIMUM_PREMIUM_MINOR, premium);
		if (risk.CoverLevel == CapybaraCodes.THIRD_PARTY_FIRE_AND_THEFT) premium *= 0.85m;

		var excess = EXCESS_MINOR + (risk.AgeOnStart < 25 ? YOUNG_DRIVER_EXCESS_MINOR : 0);
		return new Priced((long) Math.Round(premium), excess);
	}

	/// <summary>Each loading (positive) or discount (negative), as a fraction.</summary>
	private static IEnumerable<decimal> Adjustments(CapybaraRisk risk) {
		yield return risk.AgeOnStart switch {
			< 21 => 1.6m,
			< 25 => 0.9m,
			< 30 => 0.3m,
			< 70 => 0m,
			< 80 => 0.2m,
			_ => 0.5m
		};
		yield return risk.LicenceHeldMonths switch {
			< 12 => 0.5m,
			< 24 => 0.3m,
			< 36 => 0.2m,
			< 60 => 0.1m,
			_ => 0m
		};
		yield return risk.LicenceKind switch {
			"uk_provisional" => 0.6m,
			"eu_full" or "european_full" => 0.15m,
			_ => 0m
		};
		yield return risk.Fuel == "electric" ? 0.15m : risk.EngineCapacityCc switch {
			< 1200 => -0.1m,
			< 1600 => 0m,
			< 2000 => 0.15m,
			< 3000 => 0.4m,
			_ => 0.9m
		};
		yield return Math.Min(risk.ValueMinor, 25_000_000) / 4_000_000m;
		if (risk.VehicleAgeOnStart > 15) yield return 0.1m;
		yield return -Math.Min(0.55m, risk.NoClaimsYears switch {
			<= 0 => 0m,
			1 => 0.25m,
			2 => 0.35m,
			3 => 0.45m,
			_ => 0.55m
		});
		yield return Variation(risk);
	}

	/// <summary>
	/// Up to 8% either way, from a hash of the car and the driver. The cover isn't part of the hash, so it
	/// can't make less cover cost more.
	/// </summary>
	private static decimal Variation(CapybaraRisk risk) {
		var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"capybara:{risk.RegistrationMark}:{risk.BirthDate:yyyy-MM-dd}"));
		return BinaryPrimitives.ReadUInt32BigEndian(hash) / (decimal) UInt32.MaxValue * 0.16m - 0.08m;
	}
}
