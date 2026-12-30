namespace Cardinal.TrafficSimulator;

/// <summary>How many customers there are, and how they behave. Set on the command line.</summary>
public class TrafficSettings {
	public Uri Url { get; set; } = new("http://localhost:5042");

	/// <summary>How many customers are on the site at once. When one goes, another arrives.</summary>
	public int Users { get; set; } = 50;

	public double RampUpSeconds { get; set; } = 10;

	/// <summary>Zero means until somebody presses Ctrl+C.</summary>
	public double Minutes { get; set; }

	/// <summary>The average time that a customer spends on each page.</summary>
	public double PauseSeconds { get; set; } = 2;

	public int BuyPercent { get; set; } = 33;

	public int CancelPercent { get; set; } = 10;

	public int LeavePercent { get; set; } = 2;

	/// <summary>The longest that anybody waits for a car, some quotes or a policy.</summary>
	public double PatienceSeconds { get; set; } = 120;

	/// <summary>How often a page asks for news. Cardinal's scripts do it every second.</summary>
	public double PollSeconds { get; set; } = 1;

	public TimeSpan RampUp => TimeSpan.FromSeconds(RampUpSeconds);

	public TimeSpan Patience => TimeSpan.FromSeconds(PatienceSeconds);

	public TimeSpan PollInterval => TimeSpan.FromSeconds(PollSeconds);
}