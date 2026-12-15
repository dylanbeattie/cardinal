using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Http;

namespace Cardinal.FailureSimulator;

static class FailureDashboardPage {
	private record Field(string Name, string Label, string Unit, Func<FailureSettings, int> Read);

	private static readonly Field[] delayFields = [
		new(nameof(FailureSettings.DelayPercent), "Chance of a delay", "%", s => s.DelayPercent),
		new(nameof(FailureSettings.MinDelayMilliseconds), "Shortest delay", "ms", s => s.MinDelayMilliseconds),
		new(nameof(FailureSettings.MaxDelayMilliseconds), "Longest delay", "ms", s => s.MaxDelayMilliseconds)
	];

	private static readonly Field[] failureFields = [
		new(nameof(FailureSettings.DisconnectPercent), "Drop the connection", "%", s => s.DisconnectPercent),
		new(nameof(FailureSettings.ServerErrorPercent), "500 Internal Server Error", "%", s => s.ServerErrorPercent),
		new(nameof(FailureSettings.RateLimitedPercent), "429 Too Many Requests", "%", s => s.RateLimitedPercent),
		new(nameof(FailureSettings.RetryAfterSeconds), "Retry-After, sent with a 429", "s", s => s.RetryAfterSeconds),
		new(nameof(FailureSettings.GarbagePercent), "Garbage (cut-off response body)", "%", s => s.GarbagePercent)
	];

	/// <summary>
	/// Reads the dashboard form. Fields that are missing keep their current values; fields that
	/// aren't whole numbers are errors.
	/// </summary>
	public static (FailureSettings Settings, Dictionary<string, string[]> Errors) ParseForm(IFormCollection form, FailureSettings current) {
		var errors = new Dictionary<string, string[]>();
		int Read(string name, int currentValue) {
			if (!form.TryGetValue(name, out var text)) return currentValue;
			if (Int32.TryParse(text.ToString(), out var value)) return value;
			errors[name] = ["Must be a whole number."];
			return currentValue;
		}

		var settings = new FailureSettings {
			DelayPercent = Read(nameof(FailureSettings.DelayPercent), current.DelayPercent),
			MinDelayMilliseconds = Read(nameof(FailureSettings.MinDelayMilliseconds), current.MinDelayMilliseconds),
			MaxDelayMilliseconds = Read(nameof(FailureSettings.MaxDelayMilliseconds), current.MaxDelayMilliseconds),
			DisconnectPercent = Read(nameof(FailureSettings.DisconnectPercent), current.DisconnectPercent),
			ServerErrorPercent = Read(nameof(FailureSettings.ServerErrorPercent), current.ServerErrorPercent),
			RateLimitedPercent = Read(nameof(FailureSettings.RateLimitedPercent), current.RateLimitedPercent),
			RetryAfterSeconds = Read(nameof(FailureSettings.RetryAfterSeconds), current.RetryAfterSeconds),
			GarbagePercent = Read(nameof(FailureSettings.GarbagePercent), current.GarbagePercent)
		};
		return (settings, errors);
	}

	public static string Render(string serviceName, FailureSettings settings, Dictionary<string, string[]> errors, bool saved) {
		var html = HtmlEncoder.Default;
		var name = html.Encode(serviceName);

		string Fields(Field[] fields) {
			var sb = new StringBuilder();
			foreach (var field in fields) {
				var error = errors.TryGetValue(field.Name, out var messages) ? $"""<span class="error">{html.Encode(String.Join(" ", messages))}</span>""" : "";
				sb.Append($"""
					<label for="{field.Name}">{html.Encode(field.Label)}</label>
					<span><input type="number" id="{field.Name}" name="{field.Name}" value="{field.Read(settings)}" required> {field.Unit}</span>
					{error}

					""");
			}
			return sb.ToString();
		}

		var status = errors.Count > 0
			? """<p class="error">The settings haven't been changed. Fix the errors below and try again.</p>"""
			: saved ? """<p class="saved">Saved. The new settings apply from the next request.</p>""" : "";
		var totalError = errors.TryGetValue(nameof(FailureSettings.TotalFailurePercent), out var totalMessages)
			? $"""<p class="error">{html.Encode(String.Join(" ", totalMessages))}</p>""" : "";

		return $$"""
			<!DOCTYPE html>
			<html lang="en-GB">
			<head>
			<meta charset="utf-8">
			<meta name="viewport" content="width=device-width, initial-scale=1">
			<title>Failure Simulation: {{name}}</title>
			<style>
				body { font-family: system-ui, sans-serif; max-width: 40rem; margin: 2rem auto; padding: 0 1rem; line-height: 1.5; }
				fieldset { display: grid; grid-template-columns: auto auto; gap: 0.5rem 1rem; align-items: center; margin-bottom: 1rem; }
				input { width: 6rem; }
				.error { color: #b00020; grid-column: 1 / -1; }
				.saved { color: #1b5e20; }
				.note { color: #555; font-size: 0.9rem; }
				button { font-size: 1rem; padding: 0.4rem 1.2rem; }
			</style>
			</head>
			<body>
			<h1>Failure Simulation</h1>
			<p><strong>{{name}}</strong>. Changes apply straight away, and last until the service restarts.</p>
			{{status}}
			<form method="post">
			<fieldset>
				<legend>Delays</legend>
				{{Fields(delayFields)}}
			</fieldset>
			<fieldset>
				<legend>Failures</legend>
				{{Fields(failureFields)}}
			</fieldset>
			{{totalError}}
			<p class="note">The failure chances add up, and can't total more than 100%. A request can be delayed and then fail as well.</p>
			<button type="submit">Save</button>
			</form>
			<h2>Forcing a Failure</h2>
			<p class="note">Send an <code>{{FailureSimulationMiddleware.HEADER_NAME}}</code> header to choose what happens to one request:
			<code>{{String.Join("</code>, <code>", FailurePlan.ForceValues)}}</code>.</p>
			<p class="note">The same settings are available as JSON at <code>settings</code> (GET and PUT).
			There's no authentication: this is a simulated service, for local demos only.</p>
			</body>
			</html>
			""";
	}
}
