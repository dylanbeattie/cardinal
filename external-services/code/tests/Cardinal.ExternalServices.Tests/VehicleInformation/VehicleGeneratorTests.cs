using System.Text.Json;
using Cardinal.VehicleInformationService;
using Cardinal.VehicleInformationService.Generation;
using Cardinal.VehicleInformationService.Registrations;

namespace Cardinal.ExternalServices.Tests.VehicleInformation;

public class VehicleGeneratorTests {
	private static readonly DateOnly today = new(2026, 12, 15);
	private static readonly VehicleWeights weights = VehicleWeights.LoadEmbedded();
	private static readonly VehicleGenerator generator = new(weights);

	private static Vehicle Generate(string plate, DateOnly? today = null) {
		RegistrationNumber.TryParse(plate, today ?? VehicleGeneratorTests.today, out var registration, out var problem).ShouldBeTrue(problem?.Detail);
		return generator.Generate(registration, today ?? VehicleGeneratorTests.today);
	}

	private static string Json(Vehicle vehicle) => JsonSerializer.Serialize(vehicle);

	[Theory]
	[InlineData("AB12CDE")]
	[InlineData("K123ABC")]
	[InlineData("ABC123K")]
	[InlineData("ABC1234")]
	public void The_same_plate_always_gives_the_same_vehicle(string plate) {
		var first = Json(Generate(plate));
		var second = Json(new VehicleGenerator(VehicleWeights.LoadEmbedded()).Generate(Parse(plate), today));
		second.ShouldBe(first);
	}

	[Fact]
	public void The_same_plate_however_it_is_written_gives_the_same_vehicle() {
		Json(Generate("ab12 cde")).ShouldBe(Json(Generate("AB12CDE")));
	}

	[Fact]
	public void Different_plates_give_different_vehicles() {
		var vehicles = Plates(50).Select(plate => Json(generator.Generate(plate, today))).ToList();
		vehicles.Distinct().Count().ShouldBe(vehicles.Count);
	}

	// If this fails, the generator has changed, and every plate now gives a different vehicle. That might
	// be deliberate, but it breaks demos and tests that rely on a known plate: update the docs too.
	[Fact]
	public void A_known_plate_gives_a_known_vehicle() {
		var vehicle = Generate("AB12CDE");
		(vehicle.Registration, vehicle.RegistrationDate[..4], vehicle.Make, vehicle.Model).ShouldBe(("AB12CDE", "2012", "SEAT", "IBIZA"));
	}

	[Fact]
	public void The_registration_date_is_in_the_plates_issue_period() {
		var vehicle = Generate("AB62CDE");
		var registered = DateOnly.Parse(vehicle.RegistrationDate);
		registered.ShouldBeInRange(new DateOnly(2012, 9, 1), new DateOnly(2013, 2, 28));
	}

	[Fact]
	public void A_plate_issued_this_period_is_not_registered_in_the_future() {
		var vehicle = Generate("AB76CDE");
		DateOnly.Parse(vehicle.RegistrationDate).ShouldBeInRange(new DateOnly(2026, 9, 1), today);
	}

	[Fact]
	public void Every_vehicle_is_a_make_model_and_variant_from_the_data() {
		var variants = weights.Models
			.SelectMany(m => m.Variants.Select(v => (m.Make, m.Model, v.Fuel, Engine: v.EngineCc?.ToString())))
			.ToHashSet();
		foreach (var plate in Plates(500)) {
			var vehicle = generator.Generate(plate, today);
			variants.ShouldContain((vehicle.Make, vehicle.Model, vehicle.FuelType, vehicle.EngineSize));
		}
	}

	[Fact]
	public void Mot_history_starts_at_three_years_and_never_goes_backwards() {
		foreach (var plate in Plates(500)) {
			var vehicle = generator.Generate(plate, today);
			var registered = DateOnly.Parse(vehicle.RegistrationDate);
			var tests = vehicle.MotTests;
			if (registered.AddYears(3) > today) {
				tests.ShouldBeEmpty();
				continue;
			}
			var testDays = tests.Select(test => DateOnly.Parse(test.CompletedDate.AsSpan(0, 10))).ToList();
			var firstDue = registered.AddYears(3).AddDays(-31);
			testDays.ShouldAllBe(day => day >= firstDue && day >= new DateOnly(2005, 1, 1) && day <= today);
			var dates = tests.Select(t => t.CompletedDate).ToList();
			dates.ShouldBe(dates.Order(StringComparer.Ordinal));
			var miles = tests.Where(t => t.OdometerValue is not null).Select(t => Int64.Parse(t.OdometerValue!)).ToList();
			miles.ShouldBe(miles.Order());
			tests.Where(t => t.TestResult == "FAILED")
				.ShouldAllBe(test => test.Defects.Any(d => d.Type == "MAJOR" || d.Type == "FAIL" || d.Type == "DANGEROUS"));
			vehicle.LastMotTestDate.ShouldBe(tests.LastOrDefault()?.CompletedDate);
		}
	}

	private static RegistrationNumber Parse(string plate) {
		RegistrationNumber.TryParse(plate, today, out var registration, out var problem).ShouldBeTrue(problem?.Detail);
		return registration;
	}

	/// <summary>Valid current-format plates, spread across every age identifier issued so far.</summary>
	public static IEnumerable<RegistrationNumber> Plates(int count) {
		var random = new PlateRandom("test plates");
		const string LETTERS = "ABCDEFGHJKLMNOPRSTUVWXY";
		var ages = Enumerable.Range(2, 25).Concat(Enumerable.Range(51, 26)).ToArray();
		for (var i = 0; i < count; i++) {
			string Letter() => LETTERS[random.Between(0, LETTERS.Length - 1)].ToString();
			var age = ages[random.Between(0, ages.Length - 1)];
			var plate = $"{Letter()}{Letter()}{age:00}{Letter()}{Letter()}{Letter()}";
			if (RegistrationNumber.TryParse(plate, today, out var registration, out _)) yield return registration;
		}
	}
}
