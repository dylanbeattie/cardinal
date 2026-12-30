using System.CommandLine;
using System.Globalization;
using System.Numerics;

namespace Cardinal.TrafficSimulator;

/// <summary>The command line: its options, their defaults and the rules for them.</summary>
public static class TrafficCommand {
	public static RootCommand Create(Func<TrafficSettings, CancellationToken, Task> run) {
		var defaults = new TrafficSettings();
		var users = Number("--users", "Customers on the site at once", defaults.Users, 1, 10_000);
		var rampUp = Number(
			"--ramp-up",
			"Seconds until they've all arrived",
			defaults.RampUpSeconds
		);
		var minutes = Number("--minutes", "How long to run. 0: until Ctrl+C", defaults.Minutes);
		var pause = Number("--pause", "Average seconds on each page", defaults.PauseSeconds);
		var buy = Percentage("--buy", "Customers with a quote who buy it", defaults.BuyPercent);
		var cancel = Percentage(
			"--cancel",
			"Buyers who change their mind on the payment page",
			defaults.CancelPercent
		);
		var leave = Percentage("--leave", "Customers who leave at each page", defaults.LeavePercent);
		var url = new Option<Uri>("--url") {
			Description = "Where Cardinal is. It has to be on this computer",
			DefaultValueFactory = _ => defaults.Url,
			CustomParser = result => {
				// This makes a lot of requests, so don't let anybody point it at somebody else's website.
				var parsed = Uri.TryCreate(result.Tokens[0].Value, UriKind.Absolute, out var value);
				if (parsed && value is { IsLoopback: true, Scheme: "http" or "https" }) return value;
				result.AddError("--url has to be a web address on this computer.");
				return null;
			}
		};

		var command = new RootCommand("Simulated customers, all shopping for car insurance.") {
			users, rampUp, minutes, pause, buy, cancel, leave, url
		};
		command.SetAction((result, token) => run(
			new() {
				Users = result.GetValue(users),
				RampUpSeconds = result.GetValue(rampUp),
				Minutes = result.GetValue(minutes),
				PauseSeconds = result.GetValue(pause),
				BuyPercent = result.GetValue(buy),
				CancelPercent = result.GetValue(cancel),
				LeavePercent = result.GetValue(leave),
				Url = result.GetValue(url)!
			},
			token
		));
		return command;
	}

	private static Option<int> Percentage(string name, string description, int value)
		=> Number(name, $"{description}, as a percentage", value, 0, 100);

	private static Option<double> Number(string name, string description, double value)
		=> Number(name, description, value, 0, 86_400);

	private static Option<T> Number<T>(string name, string description, T value, T min, T max)
		where T : INumber<T> {
		var option = new Option<T>(name) {
			Description = description,
			DefaultValueFactory = _ => value
		};
		option.Validators.Add(result => {
			// If they didn't give us this option, there's nothing to check.
			if (result.Tokens.Count == 0) return;
			var parsed = T.TryParse(result.Tokens[0].Value, CultureInfo.InvariantCulture, out var number);
			if (!parsed || number! < min || number! > max)
				result.AddError($"{name} has to be from {min} to {max}.");
		});
		return option;
	}
}