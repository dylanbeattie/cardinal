namespace Cardinal.TrafficSimulator;

public record StepSnapshot(
	Step Step,
	int Customers,
	int Requests,
	int Errors,
	(TimeSpan Typical, TimeSpan Slow)? Times
);