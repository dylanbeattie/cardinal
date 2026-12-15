using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Cardinal.VehicleValuationService;

/// <summary>
/// Values a vehicle. There's no real price data here: it makes up a price when new, from the make's
/// rough place in the market, the engine and the fuel, then depreciates it by age and adjusts it for
/// mileage. It's plausible, and the same vehicle always gets the same value on the same day.
/// </summary>
public static class Valuer {
	/// <summary>Miles a year an average car does, for vehicles valued without a mileage.</summary>
	public const int AVERAGE_ANNUAL_MILEAGE = 7_500;

	private const int ROUND_TO = 25;

	private static readonly Dictionary<string, decimal> newPriceByMake = new(StringComparer.OrdinalIgnoreCase) {
		["ROLLS ROYCE"] = 300_000m, ["BENTLEY"] = 200_000m, ["FERRARI"] = 230_000m, ["LAMBORGHINI"] = 240_000m,
		["MCLAREN"] = 200_000m, ["ASTON MARTIN"] = 150_000m,
		["PORSCHE"] = 85_000m, ["MASERATI"] = 80_000m,
		["LAND ROVER"] = 60_000m, ["TESLA"] = 50_000m, ["JAGUAR"] = 48_000m, ["LEXUS"] = 45_000m, ["POLESTAR"] = 50_000m,
		["MERCEDES-BENZ"] = 42_000m, ["BMW"] = 40_000m, ["AUDI"] = 38_000m, ["VOLVO"] = 40_000m, ["GENESIS"] = 45_000m,
		["ALFA ROMEO"] = 35_000m, ["DS"] = 32_000m, ["CUPRA"] = 32_000m, ["MINI"] = 27_000m,
		["DACIA"] = 17_000m, ["SUZUKI"] = 18_000m, ["MG"] = 21_000m, ["SKODA"] = 24_000m, ["FIAT"] = 19_000m,
		["PERODUA"] = 9_000m, ["PROTON"] = 10_000m, ["LADA"] = 8_000m, ["DAEWOO"] = 10_000m, ["SMART"] = 17_000m
	};

	private const decimal MAINSTREAM_NEW_PRICE = 26_000m;

	public static (int Estimate, int Low, int High) Value(string make, string model, int year, string? fuel, int? engineCc, int mileage, DateOnly today) {
		var age = Math.Max(0, today.Year - year);

		// Today's price for a new one, scaled back to what it cost when it was made.
		var newPrice = newPriceByMake.GetValueOrDefault(make.Trim(), MAINSTREAM_NEW_PRICE)
			* EngineFactor(engineCc, fuel)
			* FuelFactor(fuel)
			* ModelVariation(make, model)
			* (decimal) Math.Pow(0.975, age);

		// About a fifth goes in the first year, then about 13% a year after that.
		var value = age == 0 ? newPrice * 0.92m : newPrice * 0.8m * (decimal) Math.Pow(0.87, age - 1);

		// More miles than average costs value, fewer adds it, within limits.
		var expected = Math.Max(1, age) * AVERAGE_ANNUAL_MILEAGE;
		var mileageFactor = 1 - 0.25m * (mileage - expected) / (expected + 20_000m);
		value *= Math.Clamp(mileageFactor, 0.55m, 1.2m);

		// Anything that runs is worth something, and old cars become classics.
		value = Math.Max(value, 500m);
		if (age >= 30) value = Math.Max(value, 3_500m * ModelVariation(model, make));

		var estimate = Round(value);
		return (estimate, Round(value * 0.88m), Round(value * 1.1m));
	}

	private static decimal EngineFactor(int? cc, string? fuel) {
		if (cc is null or <= 0 || IsElectric(fuel)) return 1m;
		return Math.Clamp((decimal) Math.Pow(cc.Value / 1600.0, 0.5), 0.75m, 2.2m);
	}

	private static decimal FuelFactor(string? fuel) => fuel?.Trim().ToUpperInvariant() switch {
		"ELECTRIC" => 1.3m,
		_ when fuel?.Contains("hybrid", StringComparison.OrdinalIgnoreCase) == true => 1.12m,
		_ => 1m
	};

	private static bool IsElectric(string? fuel) => String.Equals(fuel?.Trim(), "Electric", StringComparison.OrdinalIgnoreCase);

	/// <summary>Up to 15% either way, the same every time for the same make and model.</summary>
	private static decimal ModelVariation(string make, string model) {
		var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{make.Trim().ToUpperInvariant()}|{model.Trim().ToUpperInvariant()}"));
		var fraction = BinaryPrimitives.ReadUInt32LittleEndian(hash) / (decimal) UInt32.MaxValue;
		return 0.85m + fraction * 0.3m;
	}

	private static int Round(decimal value) => (int) (Math.Round(value / ROUND_TO) * ROUND_TO);
}
