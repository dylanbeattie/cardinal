using System.Globalization;
using Cardinal.Insurers.Underwriting;

namespace Cardinal.Insurers.Capybara;

/// <summary>Turns a Capybara quotation request into a proposal, collecting every problem with it.</summary>
public static class CapybaraProposal {
	private static readonly Dictionary<string, CoverType> coverLevelsByText
		= CapybaraCodes.CoverLevels.ToDictionary(level => level.Key.ToString(CultureInfo.InvariantCulture), level => level.Value);

	public static Proposal? From(QuotationRequest request, DateOnly today, List<ApiError> errors) {
		void Error(string field, string code, string message) => errors.Add(new(code, message, field));

		string Text(string? value, string field) {
			if (string.IsNullOrWhiteSpace(value)) Error(field, "required", "This field is required.");
			return value?.Trim() ?? "";
		}

		T Required<T>(T? value, string field) where T : struct {
			if (value is null) Error(field, "required", "This field is required.");
			return value ?? default;
		}

		TCode Code<TCode>(string? value, Dictionary<string, TCode> codes, string field) where TCode : struct {
			if (value is null) {
				Error(field, "required", "This field is required.");
				return default;
			}
			if (codes.TryGetValue(value, out var code)) return code;
			Error(field, "invalid_choice", $"Must be one of {string.Join(", ", codes.Keys)}.");
			return default;
		}

		var holder = request.Policyholder;
		var vehicle = request.Vehicle;
		var cover = request.Cover;
		if (holder is null) Error("policyholder", "required", "This field is required.");
		if (vehicle is null) Error("vehicle", "required", "This field is required.");
		if (cover is null) Error("cover", "required", "This field is required.");
		if (holder is null || vehicle is null || cover is null) return null;

		var birthDate = Required(holder.BirthDate, "policyholder.birth_date");
		var months = Required(holder.LicenceHeldMonths, "policyholder.licence_held_months");
		var noClaims = Required(holder.NoClaimsYears, "policyholder.no_claims_years");
		var year = Required(vehicle.YearOfManufacture, "vehicle.year_of_manufacture");
		var cc = Required(vehicle.EngineCapacityCc, "vehicle.engine_capacity_cc");
		var valueMinor = Required(vehicle.ValueMinor, "vehicle.value_minor");
		var startsAt = Required(cover.StartsAt, "cover.starts_at");
		var startDate = DateOnly.FromDateTime(startsAt.UtcDateTime);

		var proposal = new Proposal {
			Title = Text(holder.Title, "policyholder.title"),
			FirstName = Text(holder.GivenName, "policyholder.given_name"),
			LastName = Text(holder.FamilyName, "policyholder.family_name"),
			DateOfBirth = birthDate,
			LicenceType = Code(holder.LicenceKind, CapybaraCodes.LicenceKinds, "policyholder.licence_kind"),
			LicenceYears = months / 12,
			NoClaimsYears = noClaims,
			Registration = Text(vehicle.RegistrationMark, "vehicle.registration_mark").Replace(" ", "").ToUpperInvariant(),
			Make = Text(vehicle.Make, "vehicle.make"),
			Model = Text(vehicle.Model, "vehicle.model"),
			Year = year,
			EngineCc = cc,
			Fuel = Code(vehicle.Fuel, CapybaraCodes.Fuels, "vehicle.fuel"),
			VehicleValue = valueMinor / 100m,
			Cover = Code(cover.Level?.ToString(CultureInfo.InvariantCulture), coverLevelsByText, "cover.level"),
			StartDate = startDate
		};

		if (holder.BirthDate is not null && ProposalRules.CheckDateOfBirth(birthDate, today) is { } dobProblem) Error("policyholder.birth_date", "out_of_range", dobProblem);
		if (holder.LicenceHeldMonths is < 0) Error("policyholder.licence_held_months", "out_of_range", "Can't be negative.");
		if (holder.NoClaimsYears is < 0) Error("policyholder.no_claims_years", "out_of_range", "Can't be negative.");
		if (vehicle.YearOfManufacture is not null && (year < 1900 || year > today.Year + 1)) Error("vehicle.year_of_manufacture", "out_of_range", $"Must be from 1900 to {today.Year + 1}.");
		if (vehicle.EngineCapacityCc is < 0 or > 10_000) Error("vehicle.engine_capacity_cc", "out_of_range", "Must be from 0 to 10000.");
		if (vehicle.ValueMinor is <= 0) Error("vehicle.value_minor", "out_of_range", "Must be more than zero.");
		if (cover.StartsAt is not null && ProposalRules.CheckStartDate(startDate, today) is { } startProblem) Error("cover.starts_at", "out_of_range", startProblem);

		return errors.Count == 0 ? proposal : null;
	}
}
