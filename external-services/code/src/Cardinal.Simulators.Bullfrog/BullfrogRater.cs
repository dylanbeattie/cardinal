using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Cardinal.Simulators.Bullfrog;

public abstract record Terms;

public sealed record Offered(long PremiumPence, long ExcessPence) : Terms;

public sealed record Refused(string DeclineCode, string DeclineReason) : Terms;

/// <summary>
/// Bullfrog's rater. Everything is in whole pence. Each thing about the risk adds points, and each point
/// adds 1% to the base premium; then the no-claims discount and the cover come off. It's deterministic:
/// the same risk always gets the same terms.
/// </summary>
public static class BullfrogRater {
	public const long BASE_PENCE = 48_000;

	/// <summary>The least comprehensive cover costs. Less cover has a lower minimum, in proportion.</summary>
	public const long MINIMUM_PENCE = 15_000;

	public const long EXCESS_PENCE = 30_000;

	/// <summary>Added to the excess for drivers under 25.</summary>
	public const long YOUNG_DRIVER_EXCESS_PENCE = 25_000;

	public const int MINIMUM_AGE = 21;
	public const int MAXIMUM_CC = 2999;

	public static Terms Rate(BullfrogRisk risk) {
		if (risk.AgeAtStart < MINIMUM_AGE) return new Refused(BullfrogCodes.UNDER_21, $"Bullfrog doesn't insure drivers under {MINIMUM_AGE}.");
		if (risk.Cc > MAXIMUM_CC) return new Refused(BullfrogCodes.ENGINE_TOO_BIG, "Bullfrog doesn't insure engines of 3,000cc or more.");

		var points = AgePoints(risk.AgeAtStart)
			+ ExperiencePoints(risk.LicenceYears)
			+ LicencePoints(risk.LicenceCode)
			+ EnginePoints(risk.Cc, risk.FuelCode)
			+ Math.Min(risk.ValuePounds, 250_000) / 400
			+ (risk.StartDate.Year - risk.Year > 15 ? 10 : 0);

		var pence = BASE_PENCE * (100 + points) / 100;
		pence = pence * (100 - NcdPercent(risk.Ncd)) / 100;
		pence = pence * (100 + VariationPercent(risk)) / 100;
		// The cover comes off after the minimum, so less cover always costs less, even at the minimum.
		pence = Math.Max(MINIMUM_PENCE, pence) * CoverPercent(risk.CoverCode) / 100;

		var excess = EXCESS_PENCE + (risk.AgeAtStart < 25 ? YOUNG_DRIVER_EXCESS_PENCE : 0);
		return new Offered(pence, excess);
	}

	private static int AgePoints(int age) => age switch {
		< 25 => 70,
		< 30 => 25,
		< 70 => 0,
		< 80 => 30,
		_ => 70
	};

	private static int ExperiencePoints(int years) => years switch {
		< 1 => 50,
		< 2 => 30,
		< 3 => 20,
		< 5 => 10,
		_ => 0
	};

	private static int LicencePoints(string code) => code switch {
		"P" => 60,
		"I" => 40,
		"E" or "X" => 15,
		_ => 0
	};

	private static int EnginePoints(int cc, string fuel) {
		if (fuel == "E") return 15;
		return cc switch {
			< 1200 => -10,
			< 1600 => 0,
			< 2000 => 15,
			_ => 40
		};
	}

	private static int NcdPercent(int years) => years switch {
		<= 0 => 0,
		1 => 25,
		2 => 35,
		3 => 45,
		4 => 55,
		_ => 65
	};

	private static int CoverPercent(string code) => code switch {
		"C" => 100,
		"TPFT" => 85,
		_ => 70
	};

	/// <summary>
	/// From −6% to +6%, from a hash of the car and the driver. The cover isn't part of the hash, so it can't
	/// make less cover cost more.
	/// </summary>
	private static int VariationPercent(BullfrogRisk risk) {
		var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"Bullfrog|{risk.RegNo}|{risk.DateOfBirth:O}"));
		return (int) (BinaryPrimitives.ReadUInt32LittleEndian(hash) % 13) - 6;
	}
}
