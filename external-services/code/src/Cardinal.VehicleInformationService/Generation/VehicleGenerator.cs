using System.Globalization;
using Cardinal.VehicleInformationService.Registrations;

namespace Cardinal.VehicleInformationService.Generation;

/// <summary>
/// Makes up a vehicle for a registration number. The same registration always gets the same vehicle:
/// everything is chosen with a <see cref="PlateRandom"/> seeded from the plate, weighted by how common
/// each choice is in the real data.
/// </summary>
public sealed class VehicleGenerator(VehicleWeights weights) {
	private readonly Dictionary<int, long> registrationsByYear = weights.Models
		.SelectMany(model => model.Years)
		.GroupBy(year => year.Key)
		.ToDictionary(year => year.Key, year => year.Sum(y => y.Value));

	/// <summary>Makes up the vehicle as it is on <paramref name="today"/>: its MOT history stops there.</summary>
	public Vehicle Generate(RegistrationNumber registration, DateOnly today) {
		var plate = registration.Value;
		var registered = RegistrationDate(registration, today, PlateRandom.For(plate, "registered"));
		var model = PickModel(registered.Year, PlateRandom.For(plate, "model"));
		var variant = PickVariant(model, registered.Year, PlateRandom.For(plate, "variant"));

		var dates = PlateRandom.For(plate, "dates");
		var manufactured = registered.AddDays(-FromPercentiles(weights.DaysFromManufactureToRegistration, dates));
		var firstUsed = registered.AddDays(FromPercentiles(weights.DaysFromRegistrationToFirstUse, dates));
		if (firstUsed > today) firstUsed = registered;

		var colours = PlateRandom.For(plate, "colour");
		var extras = PlateRandom.For(plate, "extras");
		var motTests = new MotHistoryGenerator(weights).Generate(registration, registered, variant.Fuel, today, PlateRandom.For(plate, "mot"));

		return new() {
			Registration = plate,
			FirstUsedDate = Date(firstUsed),
			RegistrationDate = Date(registered),
			ManufactureDate = Date(manufactured),
			PrimaryColour = PickWeighted(ColoursFor(registered.Year), colours),
			SecondaryColour = PickWeighted(weights.SecondaryColours, colours),
			EngineSize = variant.EngineCc?.ToString(CultureInfo.InvariantCulture),
			Model = model.Model,
			Make = model.Make,
			FuelType = variant.Fuel,
			BodyType = VehicleExtras.BodyType(model.Make, model.Model, extras),
			Transmission = VehicleExtras.Transmission(model.Make, variant.Fuel, registered.Year, extras),
			LastMotTestDate = motTests.LastOrDefault()?.CompletedDate,
			MotTests = motTests
		};
	}

	// A day in the plate's issue period, but not in the future. A dateless plate could be on a vehicle
	// of any age, so its year is weighted by how many vehicles were registered each year.
	private DateOnly RegistrationDate(RegistrationNumber registration, DateOnly today, PlateRandom random) {
		var (from, to) = registration.IssuePeriod ?? YearPeriod(PickWeighted(registrationsByYear, random), today);
		if (to > today) to = today;
		return from.AddDays(random.Between(0, to.DayNumber - from.DayNumber));
	}

	private static (DateOnly, DateOnly) YearPeriod(int year, DateOnly today)
		=> (new DateOnly(year, 1, 1), year == today.Year ? today : new DateOnly(year, 12, 31));

	// Models registered in that year, weighted by how many were. If the year has no data (a very old
	// suffix plate, say), use the nearest year that has.
	private ModelWeights PickModel(int year, PlateRandom random) {
		var nearest = registrationsByYear.Keys.MinBy(y => (Math.Abs(y - year), y));
		var candidates = weights.Models.Where(model => model.Years.ContainsKey(nearest)).ToList();
		return random.Pick(candidates, model => model.Years[nearest]);
	}

	// The model's fuel and engine variants that were registered around that year; any variant if none were.
	private static VariantWeights PickVariant(ModelWeights model, int year, PlateRandom random) {
		var candidates = model.Variants.Where(v => v.YearFrom <= year && year <= v.YearTo).ToList();
		if (candidates.Count == 0) candidates = model.Variants;
		return random.Pick(candidates, variant => variant.N);
	}

	private Dictionary<string, long> ColoursFor(int year)
		=> weights.Colours[weights.Colours.Keys.MinBy(y => (Math.Abs(y - year), y))];

	private static T PickWeighted<T>(Dictionary<T, long> counts, PlateRandom random) where T : notnull {
		// Sort so the choice doesn't depend on the order the JSON happened to list them in.
		var items = counts.OrderBy(pair => pair.Key).ToList();
		return random.Pick(items, pair => pair.Value).Key;
	}

	/// <summary>A value from a distribution given as evenly spaced percentiles, interpolating between them.</summary>
	public static int FromPercentiles(int[] percentiles, PlateRandom random) {
		var position = random.NextDouble() * (percentiles.Length - 1);
		var index = (int) position;
		if (index >= percentiles.Length - 1) return percentiles[^1];
		var low = percentiles[index];
		var high = percentiles[index + 1];
		return (int) Math.Round(low + (high - low) * (position - index));
	}

	private static string Date(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
