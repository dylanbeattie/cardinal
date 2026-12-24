namespace Cardinal.Plumbing;

internal static class PlatformExtensions {
	/// <summary>Tells ServicePulse what this endpoint is doing.</summary>
	public static void UseServicePlatform(this EndpointConfiguration endpoint)
		=> endpoint.ConnectToServicePlatform(new() {
			ErrorQueue = "error",
			Heartbeats = new() { Enabled = true, HeartbeatsQueue = "Particular.ServiceControl" },
			MessageAudit = new() { Enabled = true, AuditQueue = "audit" },
			SagaAudit = new() { Enabled = true, SagaAuditQueue = "audit" },
			Metrics = new() {
				Enabled = true,
				MetricsQueue = "Particular.Monitoring",
				Interval = TimeSpan.FromSeconds(1)
			}
		});
}