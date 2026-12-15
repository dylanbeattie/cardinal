using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace Cardinal.VehicleInformationService.Generation;

/// <summary>
/// A random number generator seeded from a registration number, so the same plate always produces
/// the same vehicle, on every machine and every .NET version.
/// </summary>
/// <remarks>
/// <see cref="Random"/> with a seed would be simpler, but its sequence isn't guaranteed to stay the same
/// between .NET versions. This is xoshiro256** (https://prng.di.unimi.it/), seeded with the 256 bits of a
/// SHA-256 hash of the plate. It's for picking plausible values, not for anything secure.
/// </remarks>
public sealed class PlateRandom {
	private ulong s0, s1, s2, s3;

	public PlateRandom(string seed) {
		var hash = SHA256.HashData(Encoding.UTF8.GetBytes(seed));
		s0 = BinaryPrimitives.ReadUInt64LittleEndian(hash.AsSpan(0));
		s1 = BinaryPrimitives.ReadUInt64LittleEndian(hash.AsSpan(8));
		s2 = BinaryPrimitives.ReadUInt64LittleEndian(hash.AsSpan(16));
		s3 = BinaryPrimitives.ReadUInt64LittleEndian(hash.AsSpan(24));
	}

	/// <summary>A separate stream of numbers for one part of the vehicle, so adding a new part
	/// later doesn't change the parts that already exist.</summary>
	public static PlateRandom For(string plate, string part) => new($"{plate}/{part}");

	public ulong NextUInt64() {
		var result = BitOperations.RotateLeft(s1 * 5, 7) * 9;
		var t = s1 << 17;
		s2 ^= s0;
		s3 ^= s1;
		s1 ^= s2;
		s0 ^= s3;
		s2 ^= t;
		s3 = BitOperations.RotateLeft(s3, 45);
		return result;
	}

	/// <summary>A number from 0 (inclusive) to 1 (exclusive).</summary>
	public double NextDouble() => (NextUInt64() >> 11) * (1.0 / (1UL << 53));

	/// <summary>A whole number from min to max, inclusive.</summary>
	public int Between(int min, int max) => min + (int) (NextDouble() * (max - min + 1L));

	public bool Chance(double probability) => NextDouble() < probability;

	/// <summary>Picks one item, with probability in proportion to its weight.</summary>
	public T Pick<T>(IReadOnlyList<T> items, Func<T, double> weight) {
		var total = items.Sum(weight);
		var roll = NextDouble() * total;
		foreach (var item in items) {
			roll -= weight(item);
			if (roll < 0) return item;
		}
		return items[^1];
	}
}
