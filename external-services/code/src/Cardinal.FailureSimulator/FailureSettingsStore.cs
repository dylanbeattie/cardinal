namespace Cardinal.FailureSimulator;

/// <summary>
/// The live settings. They start from configuration, the dashboard changes them, and a restart
/// puts them back to the configured values.
/// </summary>
public sealed class FailureSettingsStore(FailureSettings initial) {
	private volatile FailureSettings current = initial;

	public FailureSettings Current => current;

	/// <summary>Replaces the settings if they're valid. Returns the validation errors, if any.</summary>
	public Dictionary<string, string[]> TryUpdate(FailureSettings settings) {
		var errors = settings.Validate();
		if (errors.Count == 0) current = settings;
		return errors;
	}
}
