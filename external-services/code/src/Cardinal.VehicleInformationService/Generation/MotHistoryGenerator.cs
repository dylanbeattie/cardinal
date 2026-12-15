using System.Globalization;
using Cardinal.VehicleInformationService.Registrations;

namespace Cardinal.VehicleInformationService.Generation;

/// <summary>
/// Makes up a plausible MOT history. The first MOT is due on the third anniversary of registration,
/// then every year. A vehicle drives a steady-ish number of miles a year, tests fail as often as real
/// tests at that age do, and a failed test is followed by a retest.
/// </summary>
public sealed class MotHistoryGenerator(VehicleWeights weights) {
	// Defect types changed when the MOT rules did, on 20 May 2018: before that, failures were FAIL and
	// there were no MINOR or DANGEROUS defects.
	private static readonly DateOnly newDefectCategories = new(2018, 5, 20);

	// MOT records went online in 2005, so the real history has nothing older. Earlier tests still
	// happen (the odometer goes up), but they aren't recorded.
	private static readonly DateOnly recordsStart = new(2005, 1, 1);

	public List<MotTest> Generate(RegistrationNumber registration, DateOnly registered, string fuel, DateOnly today, PlateRandom random) {
		var tests = new List<MotTest>();
		var mileage = weights.AnnualMileagePercentiles.GetValueOrDefault(fuel)
			?? weights.AnnualMileagePercentiles.OrderByDescending(f => f.Value.Length).First().Value;
		var milesPerYear = VehicleGenerator.FromPercentiles(mileage, random);
		var odometer = 0.0;
		var lastTest = registered;
		var lastCompleted = DateTime.MinValue;
		var due = registered.AddYears(3);

		while (true) {
			// Most tests happen in the month before the old certificate expires.
			var tested = due.AddDays(-random.Between(0, 30));
			if (tested > today) break;

			odometer += milesPerYear * (tested.DayNumber - lastTest.DayNumber) / 365.25 * (0.8 + random.NextDouble() * 0.4);
			var age = tested.Year - registered.Year;
			var fails = random.Chance(FailRate(age));
			var recorded = tested >= recordsStart;
			var test = Test(registration, tested, lastCompleted, fails, odometer, due, random);
			if (recorded) tests.Add(test.Test);
			lastCompleted = test.Completed;

			if (fails) {
				// The retest, often the same day and usually within a fortnight, passes.
				tested = tested.AddDays(random.Between(0, 14));
				if (tested > today) break;
				var retest = Test(registration, tested, lastCompleted, false, odometer, due, random);
				if (recorded) tests.Add(retest.Test);
				lastCompleted = retest.Completed;
			}
			lastTest = tested;
			due = due.AddYears(1);
		}
		return tests;
	}

	private double FailRate(int age) {
		var nearest = weights.MotFailRateByAge.Keys.MinBy(a => (Math.Abs(a - age), a));
		return weights.MotFailRateByAge[nearest].FailRate;
	}

	// A test on the same day as the one before it (a retest) is always later that day.
	private (MotTest Test, DateTime Completed) Test(RegistrationNumber registration, DateOnly tested, DateTime previous, bool fails, double odometer, DateOnly due, PlateRandom random) {
		var completed = new DateTime(tested, new TimeOnly(random.Between(8, 17), random.Between(0, 59), random.Between(0, 59)), DateTimeKind.Utc);
		if (completed <= previous) completed = previous.AddMinutes(random.Between(20, 180));
		var odometerResult = PickWeighted(weights.OdometerResults, random);
		var read = odometerResult == "READ";
		// A test passed early keeps the old expiry date plus a year; one passed late runs a year from the test.
		var expires = tested <= due ? due.AddYears(1).AddDays(-1) : tested.AddYears(1).AddDays(-1);

		var test = new MotTest {
			CompletedDate = completed.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture),
			MotTestNumber = 100_000_000_000 + (long) (random.NextDouble() * 899_999_999_999),
			DataSource = "DVSA",
			ExpiryDate = fails ? null : expires.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
			RegMarkTimeOfTest = registration.Value,
			TestResult = fails ? "FAILED" : "PASSED",
			OdometerValue = read ? Math.Round(odometer).ToString(CultureInfo.InvariantCulture) : null,
			OdometerUnit = read ? "MI" : null,
			OdometerResultType = odometerResult,
			Defects = Defects(fails, tested, random)
		};
		return (test, completed);
	}

	private List<MotDefect> Defects(bool fails, DateOnly tested, PlateRandom random) {
		var counts = weights.DefectCounts.GetValueOrDefault(fails ? "FAILED" : "PASSED") ?? [];
		if (counts.Count == 0) return [];
		var count = random.Pick(counts, c => c.N);
		var newRules = tested >= newDefectCategories;

		var defects = new List<MotDefect>();
		void Add(int howMany, string type) {
			var texts = weights.Defects.GetValueOrDefault(type);
			if (texts is null || texts.Count == 0) return;
			for (var i = 0; i < howMany; i++) {
				var text = random.Pick(texts, t => t.N);
				defects.Add(new(text.Dangerous, text.Text, type));
			}
		}
		Add(count.Majors, newRules ? "MAJOR" : "FAIL");
		if (newRules) Add(count.Dangerous, "DANGEROUS");
		if (newRules) Add(count.Minors, "MINOR");
		Add(count.Advisories, "ADVISORY");
		// A failed test needs at least one reason to fail.
		if (fails && !defects.Any(d => d.Type is "MAJOR" or "FAIL" or "DANGEROUS")) Add(1, newRules ? "MAJOR" : "FAIL");
		return defects;
	}

	private static string PickWeighted(Dictionary<string, long> counts, PlateRandom random)
		=> random.Pick(counts.OrderBy(pair => pair.Key).ToList(), pair => pair.Value).Key;
}
