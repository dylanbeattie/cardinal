using Cardinal.Tests.Containers;
using Testcontainers.RabbitMq;

[assembly: AssemblyFixture(typeof(RabbitMqFixture))]

namespace Cardinal.Tests.Containers;

/// <summary>A real RabbitMQ, in a container, shared by every test that needs one.</summary>
public sealed class RabbitMqFixture : IAsyncLifetime {
	private readonly RabbitMqContainer container = new RabbitMqBuilder("rabbitmq:4-management")
		.WithPortBinding(15672, assignRandomHostPort: true)
		.Build();

	public string ConnectionString => container.GetConnectionString();

	public string ManagementUrl
		=> $"http://{container.Hostname}:{container.GetMappedPublicPort(15672)}";

	public async ValueTask InitializeAsync() => await container.StartAsync();

	public ValueTask DisposeAsync() => container.DisposeAsync();
}