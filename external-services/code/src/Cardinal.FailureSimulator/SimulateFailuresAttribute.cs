namespace Cardinal.FailureSimulator;

/// <summary>
/// Marks an endpoint, controller or action as one that can fail. Endpoints without it never do,
/// so health checks, OpenAPI documents and the dashboard keep working.
/// For minimal APIs and route groups, use <c>.WithFailureSimulation()</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class SimulateFailuresAttribute : Attribute;
