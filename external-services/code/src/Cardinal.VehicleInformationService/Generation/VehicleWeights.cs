using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cardinal.VehicleInformationService.Generation;

/// <summary>
/// Aggregate counts from the DVSA bulk MOT history data, made by tools/vehicle-data/analyse.py.
/// Nothing in here identifies a real vehicle: every combination was seen at least
/// <see cref="MinimumCount"/> times.
/// </summary>
public sealed record VehicleWeights {
	public required string Source { get; init; }
	public required int MinimumCount { get; init; }
	public required List<ModelWeights> Models { get; init; }

	/// <summary>Registration year => primary colour => count.</summary>
	public required Dictionary<int, Dictionary<string, long>> Colours { get; init; }

	public required Dictionary<string, long> SecondaryColours { get; init; }

	/// <summary>Percentiles 0 to 99, in steps of 1%, of the days from manufacture to first registration.</summary>
	public required int[] DaysFromManufactureToRegistration { get; init; }

	/// <summary>Percentiles 0 to 99, in steps of 1%, of the days from first registration to first use.</summary>
	public required int[] DaysFromRegistrationToFirstUse { get; init; }

	/// <summary>Fuel type => percentiles 0 to 99, in steps of 1%, of miles driven per year.</summary>
	public required Dictionary<string, int[]> AnnualMileagePercentiles { get; init; }

	/// <summary>Vehicle age in years at the test => how often tests at that age fail.</summary>
	public required Dictionary<int, MotFailRate> MotFailRateByAge { get; init; }

	/// <summary>Test result => how many defects of each kind tests with that result have.</summary>
	public required Dictionary<string, List<DefectCount>> DefectCounts { get; init; }

	public required Dictionary<string, long> OdometerResults { get; init; }

	/// <summary>Defect type (ADVISORY, MINOR, MAJOR, DANGEROUS, FAIL, PRS) => standard defect texts.</summary>
	public required Dictionary<string, List<DefectText>> Defects { get; init; }

	public static VehicleWeights Load(Stream json)
		=> JsonSerializer.Deserialize(json, VehicleWeightsJsonContext.Default.VehicleWeights)
			?? throw new InvalidDataException("The vehicle weights file is empty.");

	/// <summary>Loads the weights embedded in this assembly.</summary>
	public static VehicleWeights LoadEmbedded() {
		using var stream = typeof(VehicleWeights).Assembly.GetManifestResourceStream("vehicle-weights.json")
			?? throw new InvalidOperationException("The vehicle-weights.json resource is missing.");
		return Load(stream);
	}
}

public sealed record ModelWeights(string Make, string Model, Dictionary<int, long> Years, List<VariantWeights> Variants);

public sealed record VariantWeights(string Fuel, int? EngineCc, long N, int YearFrom, int YearTo);

public sealed record MotFailRate(long Tests, double FailRate);

public sealed record DefectCount(int Advisories, int Minors, int Majors, int Dangerous, long N);

public sealed record DefectText(string Text, bool Dangerous, long N);

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, NumberHandling = JsonNumberHandling.AllowReadingFromString)]
[JsonSerializable(typeof(VehicleWeights))]
partial class VehicleWeightsJsonContext : JsonSerializerContext;
