using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace Cardinal.Simulators.Capybara;

/// <summary>The access tokens Capybara has issued, and when they expire.</summary>
public sealed class TokenStore(TimeProvider time) {
	private readonly ConcurrentDictionary<string, DateTimeOffset> tokens = new();

	public string Issue(TimeSpan lifetime) {
		var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
		tokens[token] = time.GetUtcNow() + lifetime;
		return token;
	}

	public bool IsValid(string token) {
		if (!tokens.TryGetValue(token, out var expires)) return false;
		if (time.GetUtcNow() < expires) return true;
		tokens.TryRemove(token, out _);
		return false;
	}
}
