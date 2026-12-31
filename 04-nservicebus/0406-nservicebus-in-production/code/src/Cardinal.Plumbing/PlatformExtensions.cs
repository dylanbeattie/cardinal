namespace Cardinal.Plumbing;

internal static class PlatformExtensions {
	extension(EndpointConfiguration endpoint) {
		/// <summary>Tells ServicePulse what this endpoint is doing.</summary>
		public void UseServicePlatform()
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
}