using Cardinal.TrafficSimulator;

namespace Cardinal.ExternalServices.Tests.Traffic;

public class TimingsTests {
	private static TimeSpan Seconds(int seconds) => TimeSpan.FromSeconds(seconds);

	[Fact]
	public void Typical_is_the_middle_and_slow_is_the_95th() {
		var timings = new Timings();
		foreach (var i in Enumerable.Range(1, 100).Reverse())
			timings.Add(ServiceHost.Start, Seconds(i));
		timings.Summarise(ServiceHost.Start).ShouldBe((Seconds(50), Seconds(95)));
	}

	[Fact]
	public void One_is_enough() {
		var timings = new Timings();
		timings.Add(ServiceHost.Start, Seconds(3));
		timings.Summarise(ServiceHost.Start).ShouldBe((Seconds(3), Seconds(3)));
	}

	[Fact]
	public void Old_ones_do_not_count() {
		var timings = new Timings();
		timings.Add(ServiceHost.Start, Seconds(100));
		timings.Add(ServiceHost.Start.AddMinutes(1), Seconds(1));
		timings.Summarise(ServiceHost.Start.AddSeconds(30)).ShouldBe((Seconds(1), Seconds(1)));
		timings.Summarise(ServiceHost.Start.AddMinutes(2)).ShouldBeNull();
	}
}