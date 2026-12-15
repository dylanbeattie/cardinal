namespace Cardinal.VehicleInformationService.Generation;

/// <summary>
/// Body type and transmission. The DVSA data has neither, so these are simple, made-up rules: plausible
/// enough for a demo, but not statistics.
/// </summary>
public static class VehicleExtras {
	// Words in a model name that give its body type away.
	private static readonly (string[] Words, string BodyType)[] modelWords = [
		(["ESTATE", "TOURER", "TOURING", "AVANT", "SW", "SPORTWAGON", "SPORTS TOURER", "VARIANT", "SHOOTING BRAKE", "ALLROAD", "V60", "V70", "V90"], "Estate"),
		(["CABRIOLET", "CABRIO", "CONVERTIBLE", "ROADSTER", "SPIDER", "SPYDER", "VOLANTE", "MX-5", "BOXSTER", "Z4", "SLK", "TT ROADSTER"], "Convertible"),
		(["COUPE", "GT", "GRAN COUPE", "CAYMAN", "RCZ", "BRZ", "GT86", "SUPRA"], "Coupe"),
		(["QASHQAI", "JUKE", "X-TRAIL", "TIGUAN", "T-ROC", "T-CROSS", "TOUAREG", "KUGA", "PUMA", "ECOSPORT", "SPORTAGE", "SORENTO",
			"TUCSON", "KONA", "SANTA FE", "RAV4", "C-HR", "YARIS CROSS", "LAND CRUISER", "CR-V", "HR-V", "CAPTUR", "KADJAR", "DUSTER",
			"MOKKA", "CROSSLAND", "GRANDLAND", "ATECA", "ARONA", "KAROQ", "KODIAQ", "KAMIQ", "3008", "2008", "5008", "C3 AIRCROSS",
			"C5 AIRCROSS", "X1", "X2", "X3", "X4", "X5", "X6", "X7", "Q2", "Q3", "Q5", "Q7", "Q8", "GLA", "GLB", "GLC", "GLE", "ML",
			"XC40", "XC60", "XC90", "EVOQUE", "DISCOVERY", "DEFENDER", "RANGE ROVER", "FREELANDER", "VELAR", "E-PACE", "F-PACE",
			"CAYENNE", "MACAN", "OUTLANDER", "ECLIPSE CROSS", "FORESTER", "OUTBACK", "XV", "VITARA", "S-CROSS", "JIMNY", "ID.4",
			"ENYAQ", "NIRO", "EV6", "IONIQ 5", "MODEL X", "MODEL Y", "COUNTRYMAN", "COMPASS", "RENEGADE", "WRANGLER"], "SUV"),
		(["ZAFIRA", "TOURAN", "SHARAN", "GALAXY", "S-MAX", "C-MAX", "B-MAX", "SCENIC", "ESPACE", "PICASSO", "BERLINGO", "MULTIPLA",
			"VERSO", "ALHAMBRA", "CADDY", "MERIVA", "NOTE", "VENGA", "2 SERIES ACTIVE TOURER", "B CLASS", "B180", "B200"], "MPV"),
		(["SALOON", "SEDAN", "MONDEO", "PASSAT", "INSIGNIA", "VECTRA", "A4", "A6", "A8", "3 SERIES", "5 SERIES", "7 SERIES", "320", "520",
			"C CLASS", "C220", "E CLASS", "E220", "S CLASS", "XE", "XF", "XJ", "S60", "S80", "S90", "AVENSIS", "CAMRY", "ACCORD", "JETTA",
			"OCTAVIA", "SUPERB", "MODEL 3", "MODEL S", "LAGUNA", "406", "407", "508", "C5", "LEXUS IS", "IS 250", "GS"], "Saloon"),
	];

	private static readonly HashSet<string> premiumMakes = ["AUDI", "BMW", "MERCEDES-BENZ", "MERCEDES", "LEXUS", "JAGUAR", "LAND ROVER", "PORSCHE", "VOLVO", "TESLA", "BENTLEY", "ROLLS ROYCE", "MASERATI"];

	public static string BodyType(string make, string model, PlateRandom random) {
		var name = $" {model} ";
		foreach (var (words, bodyType) in modelWords) {
			if (words.Any(word => name.Contains($" {word} ", StringComparison.Ordinal) || model.StartsWith(word, StringComparison.Ordinal))) return bodyType;
		}
		// Anything else is most likely a hatchback.
		return random.Pick<(string, double)>([("Hatchback", 0.8), ("Saloon", 0.1), ("Estate", 0.1)], b => b.Item2).Item1;
	}

	// Automatics were rare in the UK until recently. Electric cars have no gearbox to speak of, hybrids
	// are nearly all automatic, and premium makes lead the way.
	public static string Transmission(string make, string fuel, int year, PlateRandom random) {
		if (fuel == "Electric") return "Automatic";
		if (fuel.StartsWith("Hybrid", StringComparison.Ordinal)) return random.Chance(0.9) ? "Automatic" : "Manual";
		var automatic = year switch {
			< 1990 => 0.08,
			< 2005 => 0.12,
			< 2015 => 0.2 + (year - 2005) * 0.015,
			_ => Math.Min(0.75, 0.35 + (year - 2015) * 0.035)
		};
		if (premiumMakes.Contains(make)) automatic = Math.Min(0.95, automatic + 0.3);
		return random.Chance(automatic) ? "Automatic" : "Manual";
	}
}
