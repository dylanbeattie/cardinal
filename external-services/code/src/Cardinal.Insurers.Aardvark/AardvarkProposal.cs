using Cardinal.Insurers.Underwriting;

namespace Cardinal.Insurers.Aardvark;

/// <summary>Turns an Aardvark quote request into a proposal, collecting every problem with it.</summary>
public static class AardvarkProposal {
	public static Proposal? From(QuoteRequest request, DateOnly today, Dictionary<string, string[]> errors) {
		void Error(string field, string message) => errors[field] = [message];

		string Text(string? value, string field) {
			if (string.IsNullOrWhiteSpace(value)) Error(field, "Required.");
			return value?.Trim() ?? "";
		}

		T Required<T>(T? value, string field) where T : struct {
			if (value is null) Error(field, "Required.");
			return value ?? default;
		}

		TCode Code<TCode>(string? value, Dictionary<string, TCode> codes, string field) where TCode : struct {
			if (value is null) {
				Error(field, "Required.");
				return default;
			}
			if (codes.TryGetValue(value, out var code)) return code;
			Error(field, $"Must be one of {string.Join(", ", codes.Keys)}.");
			return default;
		}

		var driver = request.Driver;
		var vehicle = request.Vehicle;
		var cover = request.Cover;
		if (driver is null) Error("driver", "Required.");
		if (vehicle is null) Error("vehicle", "Required.");
		if (cover is null) Error("cover", "Required.");
		if (driver is null || vehicle is null || cover is null) return null;

		var dateOfBirth = Required(driver.DateOfBirth, "driver.dateOfBirth");
		var licenceYears = Required(driver.LicenceHeldYears, "driver.licenceHeldYears");
		var noClaims = Required(driver.NoClaimsBonusYears, "driver.noClaimsBonusYears");
		var year = Required(vehicle.YearOfManufacture, "vehicle.yearOfManufacture");
		var litres = Required(vehicle.EngineSizeLitres, "vehicle.engineSizeLitres");
		var value = Required(vehicle.Value, "vehicle.value");
		var startDate = Required(cover.StartDate, "cover.startDate");

		var proposal = new Proposal {
			Title = Text(driver.Title, "driver.title"),
			FirstName = Text(driver.FirstName, "driver.firstName"),
			LastName = Text(driver.LastName, "driver.lastName"),
			DateOfBirth = dateOfBirth,
			LicenceType = Code(driver.LicenceType, AardvarkCodes.LicenceTypes, "driver.licenceType"),
			LicenceYears = licenceYears,
			NoClaimsYears = noClaims,
			Registration = Text(vehicle.Registration, "vehicle.registration").Replace(" ", "").ToUpperInvariant(),
			Make = Text(vehicle.Make, "vehicle.make"),
			Model = Text(vehicle.Model, "vehicle.model"),
			Year = year,
			EngineCc = (int) Math.Round(litres * 1000),
			Fuel = Code(vehicle.FuelType, AardvarkCodes.FuelTypes, "vehicle.fuelType"),
			VehicleValue = value,
			Cover = Code(cover.Type, AardvarkCodes.CoverTypes, "cover.type"),
			StartDate = startDate
		};

		if (driver.DateOfBirth is not null && ProposalRules.CheckDateOfBirth(dateOfBirth, today) is { } dobProblem) Error("driver.dateOfBirth", dobProblem);
		if (driver.LicenceHeldYears is < 0) Error("driver.licenceHeldYears", "Can't be negative.");
		if (driver.NoClaimsBonusYears is < 0) Error("driver.noClaimsBonusYears", "Can't be negative.");
		if (vehicle.YearOfManufacture is not null && (year < 1900 || year > today.Year + 1)) Error("vehicle.yearOfManufacture", $"Must be from 1900 to {today.Year + 1}.");
		if (vehicle.EngineSizeLitres is < 0 or > 10) Error("vehicle.engineSizeLitres", "Must be from 0 to 10 litres.");
		if (vehicle.Value is <= 0) Error("vehicle.value", "Must be more than zero.");
		if (cover.StartDate is not null && ProposalRules.CheckStartDate(startDate, today) is { } startProblem) Error("cover.startDate", startProblem);

		return errors.Count == 0 ? proposal : null;
	}
}
