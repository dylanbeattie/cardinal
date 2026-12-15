using System.Globalization;
using System.Xml.Linq;
using Cardinal.Insurers.Underwriting;

namespace Cardinal.Insurers.Bullfrog;

/// <summary>An error in a Bullfrog request: its code, and what's wrong.</summary>
public sealed record BullfrogError(string Code, string Message);

/// <summary>
/// Turns a Bullfrog &lt;QuoteRequest&gt; into a proposal. Bullfrog reports only the first problem it
/// finds, so a client may fix one and then be told about the next.
/// </summary>
public static class BullfrogProposal {
	public static Proposal From(XElement request, DateOnly today) {
		if (request.Name != "QuoteRequest") throw Invalid(BullfrogCodes.INVALID_VALUE, $"Expected <QuoteRequest>, not <{request.Name}>.");
		var proposer = Child(request, "Proposer");
		var vehicle = Child(request, "Vehicle");
		var cover = Child(request, "Cover");

		var dateOfBirth = Date(Text(proposer, "DateOfBirth"), "Proposer/DateOfBirth");
		if (ProposalRules.CheckDateOfBirth(dateOfBirth, today) is { } dobProblem) throw Invalid(BullfrogCodes.INVALID_VALUE, $"Proposer/DateOfBirth: {dobProblem}");
		var startDate = Date(Attribute(cover, "StartDate"), "Cover/@StartDate");
		if (ProposalRules.CheckStartDate(startDate, today) is { } startProblem) throw Invalid(BullfrogCodes.INVALID_VALUE, $"Cover/@StartDate: {startProblem}");

		return new Proposal {
			Title = Text(proposer, "Title"),
			FirstName = Text(proposer, "Forename"),
			LastName = Text(proposer, "Surname"),
			DateOfBirth = dateOfBirth,
			LicenceType = Code(Text(proposer, "LicenceCode"), BullfrogCodes.LicenceCodes, "Proposer/LicenceCode"),
			LicenceYears = Number(Text(proposer, "LicenceYears"), "Proposer/LicenceYears", 0, 100),
			NoClaimsYears = Number(Text(proposer, "NCD"), "Proposer/NCD", 0, 100),
			Registration = Text(vehicle, "RegNo").Replace(" ", "").ToUpperInvariant(),
			Make = Text(vehicle, "Make"),
			Model = Text(vehicle, "Model"),
			Year = Number(Text(vehicle, "Year"), "Vehicle/Year", 1900, today.Year + 1),
			EngineCc = Number(Text(vehicle, "CC"), "Vehicle/CC", 0, 10_000),
			Fuel = Code(Text(vehicle, "Fuel"), BullfrogCodes.FuelCodes, "Vehicle/Fuel"),
			VehicleValue = Number(Text(vehicle, "Value"), "Vehicle/Value", 1, 10_000_000),
			Cover = Code(Attribute(cover, "Code"), BullfrogCodes.CoverCodes, "Cover/@Code"),
			StartDate = startDate
		};
	}

	private static XElement Child(XElement parent, string name)
		=> parent.Element(name) ?? throw Invalid(BullfrogCodes.MISSING_FIELD, $"Missing <{name}>.");

	private static string Text(XElement parent, string name) {
		var value = parent.Element(name)?.Value.Trim();
		if (string.IsNullOrEmpty(value)) throw Invalid(BullfrogCodes.MISSING_FIELD, $"Missing {parent.Name}/{name}.");
		return value;
	}

	private static string Attribute(XElement element, string name) {
		var value = element.Attribute(name)?.Value.Trim();
		if (string.IsNullOrEmpty(value)) throw Invalid(BullfrogCodes.MISSING_FIELD, $"Missing {element.Name}/@{name}.");
		return value;
	}

	private static DateOnly Date(string value, string field) {
		if (DateOnly.TryParseExact(value, BullfrogCodes.DATE_FORMAT, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return date;
		throw Invalid(BullfrogCodes.INVALID_VALUE, $"{field} must be a date in the format {BullfrogCodes.DATE_FORMAT}.");
	}

	private static int Number(string value, string field, int min, int max) {
		if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= min && number <= max) return number;
		throw Invalid(BullfrogCodes.INVALID_VALUE, $"{field} must be a whole number from {min} to {max}.");
	}

	private static T Code<T>(string value, Dictionary<string, T> codes, string field) {
		if (codes.TryGetValue(value, out var code)) return code;
		throw Invalid(BullfrogCodes.INVALID_VALUE, $"{field} must be one of {string.Join(", ", codes.Keys)}.");
	}

	private static BullfrogRequestException Invalid(string code, string message) => new(new(code, message));
}

public sealed class BullfrogRequestException(BullfrogError error) : Exception(error.Message) {
	public BullfrogError Error { get; } = error;
}
