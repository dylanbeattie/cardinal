using Cardinal.Plumbing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cardinal.Tests.Plumbing;

public sealed class CircuitBreakerTests {
	private readonly TestClock clock = new();
	private readonly CircuitBreaker breaker;
	private int calls;

	public CircuitBreakerTests() {
		var configuration = new ConfigurationBuilder().AddInMemoryCollection([
			new("CircuitBreaker:Failures", "3"),
			new("CircuitBreaker:BreakSeconds", "30")
		]).Build();
		breaker = new(configuration, clock, NullLogger<CircuitBreaker>.Instance);
	}

	[Fact]
	public async Task After_three_failures_in_a_row_it_stops_trying() {
		await Fail(3);

		await Should.ThrowAsync<CircuitOpenException>(Succeed);

		calls.ShouldBe(3);
	}

	[Fact]
	public async Task A_success_starts_the_count_again() {
		await Fail(2);
		await Succeed();
		await Fail(2);

		await Succeed();
	}

	[Fact]
	public async Task After_the_break_one_call_goes_through_and_success_closes_the_circuit() {
		await Fail(3);
		clock.Now += TimeSpan.FromSeconds(31);

		await Succeed();

		await Fail(2);
		await Succeed();
	}

	[Fact]
	public async Task If_that_call_fails_we_wait_again() {
		await Fail(3);
		clock.Now += TimeSpan.FromSeconds(31);
		await Fail(1);

		await Should.ThrowAsync<CircuitOpenException>(Succeed);
	}

	[Fact]
	public async Task While_that_call_is_running_nobody_else_can_try() {
		await Fail(3);
		clock.Now += TimeSpan.FromSeconds(31);
		var slow = new TaskCompletionSource<int>();
		var first = breaker.RunAsync(() => slow.Task);

		await Should.ThrowAsync<CircuitOpenException>(Succeed);

		slow.SetResult(1);
		await first;
		await Succeed();
	}

	private Task Succeed() => breaker.RunAsync(() => Task.FromResult(++calls));

	private async Task Fail(int times) {
		for (var i = 0; i < times; i++) {
			await Should.ThrowAsync<InvalidOperationException>(() => breaker.RunAsync<int>(() => {
				calls++;
				throw new InvalidOperationException("Failing on purpose.");
			}));
		}
	}

	private sealed class TestClock : TimeProvider {
		public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
		public override DateTimeOffset GetUtcNow() => Now;
	}
}