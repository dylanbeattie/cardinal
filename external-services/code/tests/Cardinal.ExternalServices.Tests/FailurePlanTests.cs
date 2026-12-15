using Cardinal.FailureSimulator;

namespace Cardinal.ExternalServices.Tests;

public class FailurePlanTests {
	static readonly FailureSettings Slices = new() {
		DisconnectPercent = 10,
		ServerErrorPercent = 20,
		RateLimitedPercent = 30,
		GarbagePercent = 15
	};

	[Theory]
	[InlineData(0, FailureMode.Disconnect)]
	[InlineData(9, FailureMode.Disconnect)]
	[InlineData(10, FailureMode.ServerError)]
	[InlineData(29, FailureMode.ServerError)]
	[InlineData(30, FailureMode.RateLimited)]
	[InlineData(59, FailureMode.RateLimited)]
	[InlineData(60, FailureMode.Garbage)]
	[InlineData(74, FailureMode.Garbage)]
	[InlineData(75, FailureMode.None)]
	[InlineData(99, FailureMode.None)]
	public void Each_failure_takes_the_next_slice_of_the_roll(int roll, FailureMode expected) {
		// The first roll is for the delay; 99 means no delay.
		var plan = FailurePlan.Roll(Slices, new ScriptedDice(99, roll));
		Assert.Equal(expected, plan.Failure);
	}

	[Fact]
	public void Nothing_fails_when_every_chance_is_zero() {
		var plan = FailurePlan.Roll(new(), new ScriptedDice(0, 0));
		Assert.Equal(FailurePlan.None, plan);
	}

	[Fact]
	public void Everything_fails_at_one_hundred_percent() {
		var plan = FailurePlan.Roll(new() { ServerErrorPercent = 100 }, new ScriptedDice(99, 99));
		Assert.Equal(FailureMode.ServerError, plan.Failure);
	}

	[Theory]
	[InlineData(49, 1234)]
	[InlineData(50, 0)]
	public void A_roll_under_the_delay_percent_delays_the_request(int roll, int expectedMilliseconds) {
		var settings = new FailureSettings { DelayPercent = 50, MinDelayMilliseconds = 1000, MaxDelayMilliseconds = 2000 };
		var dice = new ScriptedDice(roll, 99) { Between = (_, _) => 1234 };
		var plan = FailurePlan.Roll(settings, dice);
		Assert.Equal(TimeSpan.FromMilliseconds(expectedMilliseconds), plan.Delay);
	}

	[Fact]
	public void The_delay_is_between_the_minimum_and_maximum() {
		var settings = new FailureSettings { DelayPercent = 100, MinDelayMilliseconds = 1000, MaxDelayMilliseconds = 2000 };
		var dice = new ScriptedDice(0, 99) {
			Between = (min, max) => {
				Assert.Equal((1000, 2000), (min, max));
				return 1500;
			}
		};
		Assert.Equal(TimeSpan.FromMilliseconds(1500), FailurePlan.Roll(settings, dice).Delay);
	}

	[Theory]
	[InlineData("none", FailureMode.None)]
	[InlineData("disconnect", FailureMode.Disconnect)]
	[InlineData("server-error", FailureMode.ServerError)]
	[InlineData("rate-limited", FailureMode.RateLimited)]
	[InlineData("garbage", FailureMode.Garbage)]
	[InlineData(" Server-Error ", FailureMode.ServerError)]
	public void A_forced_failure_ignores_the_dice(string value, FailureMode expected) {
		var plan = FailurePlan.Force(value, new() { ServerErrorPercent = 100 }, new ScriptedDice());
		Assert.Equal(new FailurePlan(TimeSpan.Zero, expected), plan);
	}

	[Fact]
	public void A_forced_delay_uses_the_delay_settings() {
		var settings = new FailureSettings { MinDelayMilliseconds = 100, MaxDelayMilliseconds = 300 };
		var plan = FailurePlan.Force("delay", settings, new ScriptedDice());
		Assert.Equal(new FailurePlan(TimeSpan.FromMilliseconds(300), FailureMode.None), plan);
	}

	[Fact]
	public void An_unknown_forced_value_has_no_plan() {
		Assert.Null(FailurePlan.Force("explode", new(), new ScriptedDice()));
	}
}
