using Cardinal.TrafficSimulator;

namespace Cardinal.ExternalServices.Tests.Traffic;

public class TrafficCommandTests {
	private static async Task<TrafficSettings?> RunAsync(params string[] args) {
		TrafficSettings? settings = null;
		var command = TrafficCommand.Create((parsed, _) => {
			settings = parsed;
			return Task.CompletedTask;
		});
		var quiet = new StringWriter();
		await command.Parse(args).InvokeAsync(
			new() { Output = quiet, Error = quiet },
			TestContext.Current.CancellationToken
		);
		return settings;
	}

	[Fact]
	public async Task Every_option_has_a_default() {
		var settings = await RunAsync();
		settings.ShouldBeEquivalentTo(new TrafficSettings());
	}

	[Fact]
	public async Task Options_replace_the_defaults() {
		var settings = await RunAsync("--users", "200", "--pause", "0.5", "--buy", "100");
		settings!.Users.ShouldBe(200);
		settings.PauseSeconds.ShouldBe(0.5);
		settings.BuyPercent.ShouldBe(100);
	}

	[Theory]
	[InlineData("http://localhost:7000")]
	[InlineData("https://127.0.0.1:7218")]
	public async Task Local_addresses_are_allowed(string url)
		=> (await RunAsync("--url", url))!.Url.ShouldBe(new(url));

	[Theory]
	[InlineData("--url", "https://example.com")]
	[InlineData("--url", "http://192.168.1.10:5042")]
	[InlineData("--url", "http://localhost.example.com")]
	[InlineData("--url", "ftp://localhost")]
	[InlineData("--url", "localhost")]
	[InlineData("--users", "0")]
	[InlineData("--users", "lots")]
	[InlineData("--buy", "101")]
	[InlineData("--pause", "-1")]
	[InlineData("--user", "5")]
	public async Task Anything_else_does_not_run(string option, string value)
		=> (await RunAsync(option, value)).ShouldBeNull();
}