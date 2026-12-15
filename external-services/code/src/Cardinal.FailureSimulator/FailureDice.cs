namespace Cardinal.FailureSimulator;

/// <summary>The source of randomness, so tests can decide what happens.</summary>
public interface IGenerateRandomNumbers {
	/// <summary>A whole number from 0 to 99.</summary>
	int Percentile();

	/// <summary>A whole number from min to max, inclusive.</summary>
	int Between(int min, int max);
}

sealed class Randomizer : IGenerateRandomNumbers {
	public int Percentile() => Random.Shared.Next(100);
	public int Between(int min, int max) => Random.Shared.Next(min, max + 1);
}
