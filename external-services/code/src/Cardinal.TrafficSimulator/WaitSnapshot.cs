namespace Cardinal.TrafficSimulator;

public record WaitSnapshot(Wait Wait, int Count, (TimeSpan Typical, TimeSpan Slow)? Times);