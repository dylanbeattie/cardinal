namespace Cardinal.TrafficSimulator;

/// <summary>Something went wrong, so this customer can't carry on.</summary>
public class VisitFailedException(string message) : Exception(message);