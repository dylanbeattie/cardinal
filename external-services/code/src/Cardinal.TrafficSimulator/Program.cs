using System.CommandLine;
using System.Text;
using Cardinal.TrafficSimulator;
using Spectre.Console;

Console.OutputEncoding = Encoding.UTF8;

var command = TrafficCommand.Create(async (settings, cancel) => {
	using var stopping = CancellationTokenSource.CreateLinkedTokenSource(cancel);
	if (settings.Minutes > 0) stopping.CancelAfter(TimeSpan.FromMinutes(settings.Minutes));

	var statistics = new Statistics(TimeProvider.System, stopping.Token);
	var dashboard = new Dashboard(settings, statistics, AnsiConsole.Console);
	var shopper = new Shopper(settings, statistics, Random.Shared);
	var shoppers = Enumerable.Range(0, settings.Users)
		.Select(i => shopper.KeepShoppingAsync(settings.RampUp * i / settings.Users, stopping.Token))
		.ToList();
	await dashboard.ShowAsync(stopping.Token);
	await Task.WhenAll(shoppers);
	dashboard.ShowSummary();
});

// After Ctrl+C, give everybody a chance to stop, so that we can show the summary.
return await command.Parse(args).InvokeAsync(new() {
	ProcessTerminationTimeout = TimeSpan.FromSeconds(10)
});