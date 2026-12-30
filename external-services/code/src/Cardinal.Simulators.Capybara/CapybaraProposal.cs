
namespace Cardinal.Simulators.Capybara;

/// <summary>Checks a Capybara quotation request, collecting every problem with it.</summary>
public static class CapybaraProposal {
	public const int MAXIMUM_DAYS_AHEAD = 60;

	public static CapybaraRisk? From(QuotationRequest request, DateOnly today, List<ApiError> errors) {
		void Error(string field, string code, string message) => errors.Add(new(code, message, field));

		string Text(string? value, string field) {
			if (String.IsNullOrWhiteSpace(value)) Error(field, "required", "This field is required.");
			return value?.Trim() ?? "";
		}

		T Required<T>(T? value, string field) where T : struct {
			if (value is null) Error(field, "required", "This field is required.");
			return value ?? default;
		}

		T Choice<T>(T? value, T[] choices, string field) where T : notnull {
			if (value is null) Error(field, "required", "This field is required.");
			else if (!choices.Contains(value)) Error(field, "invalid_choice", $"Must be one of {String.Join(", ", choices)}.");
			return value!;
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

		Text(holder.Title, "policyholder.title");
		Text(holder.GivenName, "policyholder.given_name");
		Text(holder.FamilyName, "policyholder.family_name");
		Text(vehicle.Make, "vehicle.make");
		Text(vehicle.Model, "vehicle.model");
		var risk = new CapybaraRisk {
			BirthDate = birthDate,
			LicenceKind = Choice(holder.LicenceKind, CapybaraCodes.LicenceKinds, "policyholder.licence_kind"),
			LicenceHeldMonths = months,
			NoClaimsYears = noClaims,
			RegistrationMark = Text(vehicle.RegistrationMark, "vehicle.registration_mark").Replace(" ", "").ToUpperInvariant(),
			YearOfManufacture = year,
			EngineCapacityCc = cc,
			Fuel = Choice(vehicle.Fuel, CapybaraCodes.Fuels, "vehicle.fuel"),
			ValueMinor = valueMinor,
			CoverLevel = cover.Level is null ? Required(cover.Level, "cover.level") : Choice(cover.Level.Value, CapybaraCodes.CoverLevels, "cover.level"),
			StartsOn = startDate
		};

		if (holder.BirthDate is not null && (birthDate > today || birthDate < today.AddYears(-120))) Error("policyholder.birth_date", "out_of_range", "Must be in the last 120 years.");
		if (holder.LicenceHeldMonths is < 0) Error("policyholder.licence_held_months", "out_of_range", "Can't be negative.");
		if (holder.NoClaimsYears is < 0) Error("policyholder.no_claims_years", "out_of_range", "Can't be negative.");
		if (vehicle.YearOfManufacture is not null && (year < 1900 || year > today.Year + 1)) Error("vehicle.year_of_manufacture", "out_of_range", $"Must be from 1900 to {today.Year + 1}.");
		if (vehicle.EngineCapacityCc is < 0 or > 10_000) Error("vehicle.engine_capacity_cc", "out_of_range", "Must be from 0 to 10000.");
		if (vehicle.ValueMinor is <= 0) Error("vehicle.value_minor", "out_of_range", "Must be more than zero.");
		if (cover.StartsAt is not null && (startDate < today || startDate > today.AddDays(MAXIMUM_DAYS_AHEAD))) Error("cover.starts_at", "out_of_range", $"Must be from today to {MAXIMUM_DAYS_AHEAD} days ahead.");

		return errors.Count == 0 ? risk : null;
	}
}
