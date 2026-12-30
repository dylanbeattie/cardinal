namespace Cardinal.Simulators.Aardvark;

/// <summary>Turns an Aardvark quote request into a risk to rate, collecting every problem with it.</summary>
public static class AardvarkProposal {
	public const int MAXIMUM_DAYS_AHEAD = 60;

	public static AardvarkRisk? From(QuoteRequest request, DateOnly today, Dictionary<string, string[]> errors) {
		void Error(string field, string message) => errors[field] = [message];

		string Text(string? value, string field) {
			if (String.IsNullOrWhiteSpace(value)) Error(field, "Required.");
			return value?.Trim() ?? "";
		}

		T Required<T>(T? value, string field) where T : struct {
			if (value is null) Error(field, "Required.");
			return value ?? default;
		}

		string Code(string? value, string[] codes, string field) {
			if (value is null) Error(field, "Required.");
			else if (!codes.Contains(value)) Error(field, $"Must be one of {String.Join(", ", codes)}.");
			return value ?? "";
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

		var risk = new AardvarkRisk {
			DateOfBirth = dateOfBirth,
			LicenceType = Code(driver.LicenceType, AardvarkCodes.LicenceTypes, "driver.licenceType"),
			LicenceHeldYears = licenceYears,
			NoClaimsBonusYears = noClaims,
			Registration = Text(vehicle.Registration, "vehicle.registration").Replace(" ", "").ToUpperInvariant(),
			YearOfManufacture = year,
			EngineSizeLitres = litres,
			FuelType = Code(vehicle.FuelType, AardvarkCodes.FuelTypes, "vehicle.fuelType"),
			Value = value,
			CoverType = Code(cover.Type, AardvarkCodes.CoverTypes, "cover.type"),
			StartDate = startDate
		};
		Text(driver.Title, "driver.title");
		Text(driver.FirstName, "driver.firstName");
		Text(driver.LastName, "driver.lastName");
		Text(vehicle.Make, "vehicle.make");
		Text(vehicle.Model, "vehicle.model");

		if (driver.DateOfBirth is not null && dateOfBirth > today) Error("driver.dateOfBirth", "Can't be in the future.");
		if (driver.DateOfBirth is not null && dateOfBirth < today.AddYears(-120)) Error("driver.dateOfBirth", "Can't be more than 120 years ago.");
		if (driver.LicenceHeldYears is < 0) Error("driver.licenceHeldYears", "Can't be negative.");
		if (driver.NoClaimsBonusYears is < 0) Error("driver.noClaimsBonusYears", "Can't be negative.");
		if (vehicle.YearOfManufacture is not null && (year < 1900 || year > today.Year + 1)) Error("vehicle.yearOfManufacture", $"Must be from 1900 to {today.Year + 1}.");
		if (vehicle.EngineSizeLitres is < 0 or > 10) Error("vehicle.engineSizeLitres", "Must be from 0 to 10 litres.");
		if (vehicle.Value is <= 0) Error("vehicle.value", "Must be more than zero.");
		if (cover.StartDate is not null && startDate < today) Error("cover.startDate", "Cover can't start in the past.");
		if (cover.StartDate is not null && startDate > today.AddDays(MAXIMUM_DAYS_AHEAD)) Error("cover.startDate", $"Cover must start within {MAXIMUM_DAYS_AHEAD} days.");

		return errors.Count == 0 ? risk : null;
	}
}
