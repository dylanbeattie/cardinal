using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Cardinal.Plumbing;

public static class EndpointExtensions {
	extension(IHostApplicationBuilder builder) {
		/// <summary>Connects this program to RabbitMQ, and finds all of its message handlers.</summary>
		/// <param name="name">Also the name of its queue. Every copy of a service shares one.</param>
		/// <param name="customise">For anything that the other endpoints don't need.</param>
		public void AddEndpoint(
			string name,
			Action<EndpointConfiguration, RoutingSettings>? customise = null
		) {
			var transport = new RabbitMQTransport(
				RoutingTopology.Conventional(QueueType.Quorum),
				builder.Configuration.GetConnectionString("rabbitmq")
					?? throw new InvalidOperationException(
						"There's no connection string for RabbitMQ. Run Cardinal.AppHost, which sets one."
					)
			);
			// NServiceBus checks how RabbitMQ is set up. Aspire picks the port, so we have to pass it on.
			if (builder.Configuration["RabbitMq:ManagementUrl"] is { } url) {
				transport.ManagementApiConfiguration = new(url);
			}

			var endpoint = new EndpointConfiguration(name);
			var routing = endpoint.UseTransport(transport);
			endpoint.UseSerialization<SystemJsonSerializer>();
			endpoint.EnableInstallers();
			endpoint.SendFailedMessagesTo("error");
			endpoint.Recoverability()
				.Immediate(immediate => immediate.NumberOfRetries(0))
				.Delayed(delayed => delayed.NumberOfRetries(2).TimeIncrease(TimeSpan.FromSeconds(1)));
			endpoint.Pipeline.Register(new SameTraceBehavior(), "Keeps an event in its sender's trace.");

			if (builder.Configuration.GetValue("ServicePulse", false)) endpoint.UseServicePlatform();
			customise?.Invoke(endpoint, routing);
			builder.Services.AddNServiceBusEndpoint(endpoint);
		}
	}
}