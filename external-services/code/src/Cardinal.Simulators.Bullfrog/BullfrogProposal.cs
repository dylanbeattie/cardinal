using System.Globalization;
using System.Xml.Linq;

namespace Cardinal.Simulators.Bullfrog;

/// <summary>An error in a Bullfrog request: its code, and what's wrong.</summary>
public sealed record BullfrogError(string Code, string Message);

/// <summary>
/// Turns a Bullfrog &lt;QuoteRequest&gt; into a risk to rate. Bullfrog reports only the first problem it
/// finds, so a client may fix one and then be told about the next.
/// </summary>
public static class BullfrogProposal {
	public const int MAXIMUM_DAYS_AHEAD = 60;

	public static BullfrogRisk From(XElement request, DateOnly today) {
		if (request.Name != "QuoteRequest") throw Invalid(BullfrogCodes.INVALID_VALUE, $"Expected <QuoteRequest>, not <{request.Name}>.");
		var proposer = Child(request, "Proposer");
		var vehicle = Child(request, "Vehicle");
		var cover = Child(request, "Cover");

		var dateOfBirth = Date(Text(proposer, "DateOfBirth"), "Proposer/DateOfBirth");
		if (dateOfBirth > today || dateOfBirth < today.AddYears(-120)) throw Invalid(BullfrogCodes.INVALID_VALUE, "Proposer/DateOfBirth is out of range.");
		var startDate = Date(Attribute(cover, "StartDate"), "Cover/@StartDate");
		if (startDate < today || startDate > today.AddDays(MAXIMUM_DAYS_AHEAD)) throw Invalid(BullfrogCodes.INVALID_VALUE, $"Cover/@StartDate must be from today to {MAXIMUM_DAYS_AHEAD} days ahead.");

		Text(proposer, "Title");
		Text(proposer, "Forename");
		Text(proposer, "Surname");
		var licence = Code(Text(proposer, "LicenceCode"), BullfrogCodes.LicenceCodes, "Proposer/LicenceCode");
		var licenceYears = Number(Text(proposer, "LicenceYears"), "Proposer/LicenceYears", 0, 100);
		var ncd = Number(Text(proposer, "NCD"), "Proposer/NCD", 0, 100);
		var regNo = Text(vehicle, "RegNo").Replace(" ", "").ToUpperInvariant();
		Text(vehicle, "Make");
		Text(vehicle, "Model");
		return new BullfrogRisk {
			DateOfBirth = dateOfBirth,
			LicenceCode = licence,
			LicenceYears = licenceYears,
			Ncd = ncd,
			RegNo = regNo,
			Year = Number(Text(vehicle, "Year"), "Vehicle/Year", 1900, today.Year + 1),
			Cc = Number(Text(vehicle, "CC"), "Vehicle/CC", 0, 10_000),
			FuelCode = Code(Text(vehicle, "Fuel"), BullfrogCodes.FuelCodes, "Vehicle/Fuel"),
			ValuePounds = Number(Text(vehicle, "Value"), "Vehicle/Value", 1, 10_000_000),
			CoverCode = Code(Attribute(cover, "Code"), BullfrogCodes.CoverCodes, "Cover/@Code"),
			StartDate = startDate
		};
	}

	private static XElement Child(XElement parent, string name)
		=> parent.Element(name) ?? throw Invalid(BullfrogCodes.MISSING_FIELD, $"Missing <{name}>.");

	private static string Text(XElement parent, string name) {
		var value = parent.Element(name)?.Value.Trim();
		if (String.IsNullOrEmpty(value)) throw Invalid(BullfrogCodes.MISSING_FIELD, $"Missing {parent.Name}/{name}.");
		return value;
	}

	private static string Attribute(XElement element, string name) {
		var value = element.Attribute(name)?.Value.Trim();
		if (String.IsNullOrEmpty(value)) throw Invalid(BullfrogCodes.MISSING_FIELD, $"Missing {element.Name}/@{name}.");
		return value;
	}

	private static DateOnly Date(string value, string field) {
		if (DateOnly.TryParseExact(value, BullfrogCodes.DATE_FORMAT, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return date;
		throw Invalid(BullfrogCodes.INVALID_VALUE, $"{field} must be a date in the format {BullfrogCodes.DATE_FORMAT}.");
	}

	private static int Number(string value, string field, int min, int max) {
		if (Int32.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= min && number <= max) return number;
		throw Invalid(BullfrogCodes.INVALID_VALUE, $"{field} must be a whole number from {min} to {max}.");
	}

	private static string Code(string value, string[] codes, string field) {
		if (codes.Contains(value)) return value;
		throw Invalid(BullfrogCodes.INVALID_VALUE, $"{field} must be one of {String.Join(", ", codes)}.");
	}

	private static BullfrogRequestException Invalid(string code, string message) => new(new(code, message));
}

public sealed class BullfrogRequestException(BullfrogError error) : Exception(error.Message) {
	public BullfrogError Error { get; } = error;
}
