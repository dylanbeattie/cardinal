using Cardinal.FailureSimulator;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Cardinal.ExternalServices.Tests;

public class FailureSettingsTests {
	[Fact]
	public void The_defaults_are_valid_and_never_fail() {
		var settings = new FailureSettings();
		Assert.Empty(settings.Validate());
		Assert.Equal(0, settings.DelayPercent);
		Assert.Equal(0, settings.TotalFailurePercent);
	}

	public static TheoryData<FailureSettings, string> InvalidSettings => new() {
		{ new() { DelayPercent = -1 }, nameof(FailureSettings.DelayPercent) },
		{ new() { DelayPercent = 101 }, nameof(FailureSettings.DelayPercent) },
		{ new() { DisconnectPercent = 101 }, nameof(FailureSettings.DisconnectPercent) },
		{ new() { ServerErrorPercent = -5 }, nameof(FailureSettings.ServerErrorPercent) },
		{ new() { RateLimitedPercent = 200 }, nameof(FailureSettings.RateLimitedPercent) },
		{ new() { GarbagePercent = -1 }, nameof(FailureSettings.GarbagePercent) },
		{ new() { MinDelayMilliseconds = -1, MaxDelayMilliseconds = 10 }, nameof(FailureSettings.MinDelayMilliseconds) },
		{ new() { MinDelayMilliseconds = 2000, MaxDelayMilliseconds = 1000 }, nameof(FailureSettings.MaxDelayMilliseconds) },
		{ new() { RetryAfterSeconds = -1 }, nameof(FailureSettings.RetryAfterSeconds) },
		{ new() { ServerErrorPercent = 60, GarbagePercent = 50 }, nameof(FailureSettings.TotalFailurePercent) }
	};

	[Theory]
	[MemberData(nameof(InvalidSettings))]
	public void Invalid_settings_are_reported_by_name(FailureSettings settings, string property) {
		Assert.Contains(property, settings.Validate().Keys);
	}

	[Fact]
	public void Failure_chances_can_add_up_to_exactly_one_hundred() {
		var settings = new FailureSettings { DisconnectPercent = 25, ServerErrorPercent = 25, RateLimitedPercent = 25, GarbagePercent = 25 };
		Assert.Empty(settings.Validate());
	}

	[Fact]
	public void Settings_are_read_from_configuration() {
		var expected = new FailureSettings {
			DelayPercent = 10,
			MinDelayMilliseconds = 100,
			MaxDelayMilliseconds = 900,
			DisconnectPercent = 1,
			ServerErrorPercent = 2,
			RateLimitedPercent = 3,
			RetryAfterSeconds = 30,
			GarbagePercent = 4
		};
		var services = new ServiceCollection().AddFailureSimulation(Configuration(expected)).BuildServiceProvider();
		Assert.Equal(expected, services.GetRequiredService<FailureSettingsStore>().Current);
	}

	[Fact]
	public void Invalid_configuration_stops_the_service_starting() {
		var configuration = Configuration(new() { ServerErrorPercent = 150 });
		var error = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddFailureSimulation(configuration));
		Assert.Contains(nameof(FailureSettings.ServerErrorPercent), error.Message);
	}

	[Fact]
	public void The_store_keeps_its_settings_when_an_update_is_invalid() {
		var store = new FailureSettingsStore(new() { DelayPercent = 5 });
		var errors = store.TryUpdate(new() { DelayPercent = 500 });
		Assert.NotEmpty(errors);
		Assert.Equal(5, store.Current.DelayPercent);
	}

	static IConfiguration Configuration(FailureSettings settings)
		=> new ConfigurationBuilder().AddInMemoryCollection(TestService.ToConfiguration(settings)).Build();
}
