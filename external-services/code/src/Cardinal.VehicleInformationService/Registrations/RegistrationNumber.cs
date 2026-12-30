using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Cardinal.VehicleInformationService.Registrations;

public enum RegistrationFormat {
	/// <summary>Since September 2001: AB12 CDE. The two digits are the age identifier.</summary>
	Current,
	/// <summary>August 1983 to August 2001: A123 BCD. The first letter gives the year.</summary>
	Prefix,
	/// <summary>1963 to 1983: ABC 123D. The last letter gives the year.</summary>
	Suffix,
	/// <summary>Before 1963, and cherished plates: ABC 1234 or 1234 ABC. No year at all.</summary>
	Dateless
}

/// <summary>
/// A UK registration number that's plausible: the right shape, with letters and age identifiers that are
/// actually issued, and not from the future. It isn't checked against any real register.
/// </summary>
public sealed partial record RegistrationNumber {
	/// <summary>Upper case, with no spaces: AB12CDE. The same plate always normalises the same way.</summary>
	public string Value { get; }

	/// <summary>How the plate is written: AB12 CDE.</summary>
	public string Display { get; }

	public RegistrationFormat Format { get; }

	/// <summary>
	/// The first and last days on which a vehicle could have been registered with this plate,
	/// or null for a dateless plate.
	/// </summary>
	public (DateOnly From, DateOnly To)? IssuePeriod { get; }

	private RegistrationNumber(string value, string display, RegistrationFormat format, (DateOnly, DateOnly)? issuePeriod) {
		Value = value;
		Display = display;
		Format = format;
		IssuePeriod = issuePeriod;
	}

	public override string ToString() => Display;

	/// <summary>
	/// Parses a registration. Returns false, with a reason, if it isn't in a UK format, or if it is but
	/// had never been issued by <paramref name="today"/>.
	/// </summary>
	public static bool TryParse(string? input, DateOnly today, [NotNullWhen(true)] out RegistrationNumber? registration, [NotNullWhen(false)] out RegistrationProblem? problem) {
		registration = null;
		var value = (input ?? "").Replace(" ", "").ToUpperInvariant();
		problem = null;
		var invalid = value switch {
			"" => "A registration number is required.",
			{ Length: > 7 } => "A UK registration number has at most seven letters and digits.",
			_ when !LettersAndDigits().IsMatch(value) => "A UK registration number has only letters and digits.",
			_ => null
		};
		if (invalid is not null) {
			problem = new(false, invalid);
			return false;
		}

		foreach (var parse in parsers) {
			registration = parse(value, today, out var reason);
			if (registration is not null) return true;
			if (reason is not null) problem ??= new(true, reason);
		}
		problem ??= new(false, $"'{value}' isn't in any UK registration number format.");
		return false;
	}

	// Returns null with no problem if the value isn't in this format, or with one if it is, but was never issued.
	private delegate RegistrationNumber? Parser(string value, DateOnly today, out string? problem);

	// The formats can't be confused with each other, so the order only decides which problem we
	// report when a plate is nearly, but not quite, in more than one format.
	private static readonly Parser[] parsers = [ParseCurrent, ParsePrefix, ParseSuffix, ParseDateless];

	// AB12 CDE. The first two letters are the area: no area starts with I, J, Q, T, U or Z, or has I, Q
	// or Z second. The three random letters can't be I or Q. The age identifier is the year for plates
	// issued from March (02 = March 2002) and the year plus 50 for plates issued from September
	// (51 = September 2001). 01 and 50 were never issued.
	private static RegistrationNumber? ParseCurrent(string value, DateOnly today, out string? problem) {
		problem = null;
		var match = CurrentFormat().Match(value);
		if (!match.Success) return null;

		var area = match.Groups["area"].Value;
		if (!AreaCode().IsMatch(area)) {
			problem = $"There's no area with the code {area}.";
			return null;
		}
		var age = Int32.Parse(match.Groups["age"].Value);
		if (age is 0 or 1 or 50) {
			problem = $"The age identifier {age:00} was never issued.";
			return null;
		}
		var from = age < 50 ? new DateOnly(2000 + age, 3, 1) : new DateOnly(2000 + age - 50, 9, 1);
		var to = from.AddMonths(6).AddDays(-1);
		if (from <= today) return new(value, $"{value[..4]} {value[4..]}", RegistrationFormat.Current, (from, to));
		problem = $"The age identifier {age:00} won't be issued until {from:MMMM yyyy}.";
		return null;
	}

	// A123 BCD: the year letter, a serial number from 1 to 999, then three letters. Annual from A
	// (August 1983) to S (August 1998), then twice a year from T (March 1999) to Y (March 2001).
	// I, O, Q, U and Z were never year letters.
	private static RegistrationNumber? ParsePrefix(string value, DateOnly _, out string? problem) {
		problem = null;
		var match = PrefixFormat().Match(value);
		if (!match.Success) return null;

		var letter = match.Groups["year"].Value[0];
		if (prefixPeriods.TryGetValue(letter, out var period))
			return new(value, $"{value[..^3]} {value[^3..]}", RegistrationFormat.Prefix, period);
		problem = $"{letter} was never a year letter for prefix registrations.";
		return null;
	}

	// ABC 123D: three letters, a serial number from 1 to 999, then the year letter, which changed
	// every January from A (1963) to E (1967), and every August from F (August 1967) to Y (August 1982).
	private static RegistrationNumber? ParseSuffix(string value, DateOnly _, out string? problem) {
		problem = null;
		var match = SuffixFormat().Match(value);
		if (!match.Success) return null;

		var letter = match.Groups["year"].Value[0];
		if (suffixPeriods.TryGetValue(letter, out var period))
			return new(value, $"{value[..3]} {value[3..]}", RegistrationFormat.Suffix, period);
		problem = $"{letter} was never a year letter for suffix registrations.";
		return null;
	}

	// Up to three letters and up to four digits, either way round: ABC 1234, 1234 ABC. These carry no
	// date, and are often moved onto newer cars as cherished plates.
	private static RegistrationNumber? ParseDateless(string value, DateOnly _, out string? problem) {
		problem = null;
		var match = DatelessFormat().Match(value);
		if (!match.Success) return null;
		var split = match.Groups["first"].Value.Length;
		return new(value, $"{value[..split]} {value[split..]}", RegistrationFormat.Dateless, null);
	}

	private static (DateOnly, DateOnly) Period(int year, int month, int months = 12)
		=> (new DateOnly(year, month, 1), new DateOnly(year, month, 1).AddMonths(months).AddDays(-1));

	private static readonly Dictionary<char, (DateOnly, DateOnly)> prefixPeriods = new() {
		['A'] = Period(1983, 8), ['B'] = Period(1984, 8), ['C'] = Period(1985, 8), ['D'] = Period(1986, 8),
		['E'] = Period(1987, 8), ['F'] = Period(1988, 8), ['G'] = Period(1989, 8), ['H'] = Period(1990, 8),
		['J'] = Period(1991, 8), ['K'] = Period(1992, 8), ['L'] = Period(1993, 8), ['M'] = Period(1994, 8),
		['N'] = Period(1995, 8), ['P'] = Period(1996, 8), ['R'] = Period(1997, 8), ['S'] = Period(1998, 8, 7),
		['T'] = Period(1999, 3, 6), ['V'] = Period(1999, 9, 6), ['W'] = Period(2000, 3, 6), ['X'] = Period(2000, 9, 6),
		['Y'] = Period(2001, 3, 6)
	};

	private static readonly Dictionary<char, (DateOnly, DateOnly)> suffixPeriods = new() {
		['A'] = Period(1963, 1), ['B'] = Period(1964, 1), ['C'] = Period(1965, 1), ['D'] = Period(1966, 1),
		['E'] = Period(1967, 1, 7), ['F'] = Period(1967, 8), ['G'] = Period(1968, 8), ['H'] = Period(1969, 8),
		['J'] = Period(1970, 8), ['K'] = Period(1971, 8), ['L'] = Period(1972, 8), ['M'] = Period(1973, 8),
		['N'] = Period(1974, 8), ['P'] = Period(1975, 8), ['R'] = Period(1976, 8), ['S'] = Period(1977, 8),
		['T'] = Period(1978, 8), ['V'] = Period(1979, 8), ['W'] = Period(1980, 8), ['X'] = Period(1981, 8),
		['Y'] = Period(1982, 8)
	};

	[GeneratedRegex("^[A-Z0-9]+$")]
	private static partial Regex LettersAndDigits();

	[GeneratedRegex("^(?<area>[A-Z]{2})(?<age>[0-9]{2})[A-HJ-PR-Z]{3}$")]
	private static partial Regex CurrentFormat();

	[GeneratedRegex("^[A-HK-PRSV-Y][A-HJ-PR-Y]$")]
	private static partial Regex AreaCode();

	[GeneratedRegex("^(?<year>[A-Z])[1-9][0-9]{0,2}[A-HJ-PR-Z]{3}$")]
	private static partial Regex PrefixFormat();

	[GeneratedRegex("^[A-HJ-PR-Z]{3}[1-9][0-9]{0,2}(?<year>[A-Z])$")]
	private static partial Regex SuffixFormat();

	[GeneratedRegex("^(?<first>[A-Z]{1,3})[1-9][0-9]{0,3}$|^(?<first>[1-9][0-9]{0,3})[A-Z]{1,3}$")]
	private static partial Regex DatelessFormat();
}
