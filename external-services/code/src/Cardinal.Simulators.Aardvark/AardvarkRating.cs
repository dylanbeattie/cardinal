using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Cardinal.Simulators.Aardvark;

public abstract record Rating;

public sealed record Accepted(decimal AnnualPremium, decimal CompulsoryExcess) : Rating;

public sealed record Rejected(string Code, string Reason) : Rating;

/// <summary>
/// Aardvark's rating engine: a base premium in pounds, multiplied by a factor for each thing about the risk.
/// It's a plausible caricature of motor insurance pricing, and it's deterministic: the same risk always
/// gets the same price.
/// </summary>
public static class AardvarkRating {
	public const decimal BASE_PREMIUM = 520m;

	/// <summary>The least comprehensive cover costs. Less cover has a lower minimum, in proportion.</summary>
	public const decimal MINIMUM_PREMIUM = 150m;

	public const decimal COMPULSORY_EXCESS = 250m;

	/// <summary>Added to the excess for drivers under 25.</summary>
	public const decimal YOUNG_DRIVER_EXCESS = 250m;

	public const decimal MAXIMUM_VALUE = 75_000m;

	public static Rating Rate(AardvarkRisk risk) {
		if (risk.DriverAge < 17) return new Rejected(AardvarkCodes.TOO_YOUNG, "Drivers must be at least 17.");
		if (risk.LicenceType == AardvarkCodes.PROVISIONAL_UK) return new Rejected(AardvarkCodes.PROVISIONAL_LICENCE, "Aardvark doesn't insure drivers with a provisional licence.");
		if (risk.Value > MAXIMUM_VALUE) return new Rejected(AardvarkCodes.VEHICLE_VALUE, $"Aardvark doesn't insure vehicles worth more than £{MAXIMUM_VALUE:N0}.");

		var premium = BASE_PREMIUM
			* AgeFactor(risk.DriverAge)
			* ExperienceFactor(risk.LicenceHeldYears)
			* LicenceFactor(risk.LicenceType)
			* EngineFactor(risk.EngineSizeLitres, risk.FuelType)
			* (1 + Math.Min(risk.Value, MAXIMUM_VALUE) / 40_000m)
			* (risk.StartDate.Year - risk.YearOfManufacture > 15 ? 1.1m : 1m)
			* (1 - NoClaimsDiscount(risk.NoClaimsBonusYears))
			* Variation(risk);
		// The cover factor applies after the minimum, so less cover always costs less, even at the minimum.
		premium = Math.Round(Math.Max(MINIMUM_PREMIUM, premium) * CoverFactor(risk.CoverType), 2);

		var excess = COMPULSORY_EXCESS + (risk.DriverAge < 25 ? YOUNG_DRIVER_EXCESS : 0m);
		return new Accepted(premium, excess);
	}

	private static decimal AgeFactor(int age) => age switch {
		< 21 => 2.9m,
		< 25 => 2.1m,
		< 30 => 1.35m,
		< 70 => 1.0m,
		< 80 => 1.1m,
		_ => 1.3m
	};

	private static decimal ExperienceFactor(int years) => years switch {
		< 1 => 1.5m,
		< 2 => 1.3m,
		< 3 => 1.2m,
		< 5 => 1.1m,
		_ => 1.0m
	};

	private static decimal LicenceFactor(string licence) => licence switch {
		AardvarkCodes.FULL_INTERNATIONAL => 1.4m,
		AardvarkCodes.FULL_EU or AardvarkCodes.FULL_EUROPEAN => 1.15m,
		_ => 1.0m
	};

	private static decimal EngineFactor(decimal litres, string fuel) {
		// Electric cars have no engine size, but cost more to repair.
		if (fuel == AardvarkCodes.ELECTRIC) return 1.15m;
		return litres switch {
			< 1.2m => 0.9m,
			< 1.6m => 1.0m,
			< 2.0m => 1.15m,
			< 3.0m => 1.4m,
			_ => 1.9m
		};
	}

	private static decimal NoClaimsDiscount(int years) => years switch {
		<= 0 => 0m,
		1 => 0.25m,
		2 => 0.35m,
		3 => 0.45m,
		4 => 0.55m,
		_ => 0.6m
	};

	private static decimal CoverFactor(string cover) => cover switch {
		AardvarkCodes.COMPREHENSIVE => 1.0m,
		AardvarkCodes.THIRD_PARTY_FIRE_AND_THEFT => 0.85m,
		_ => 0.7m
	};

	/// <summary>
	/// Up to 8% either way, from a hash of the car and the driver, so the price is the same every time. The
	/// cover isn't part of the hash, so it can't make less cover cost more.
	/// </summary>
	private static decimal Variation(AardvarkRisk risk) {
		var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"Aardvark|{risk.Registration}|{risk.DateOfBirth:O}"));
		var fraction = BinaryPrimitives.ReadUInt32LittleEndian(hash) / (decimal) UInt32.MaxValue;
		return 0.92m + fraction * 0.16m;
	}
}
