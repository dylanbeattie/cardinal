using Cardinal.Tests.Plumbing;
using Testcontainers.RabbitMq;

[assembly: AssemblyFixture(typeof(RabbitMqFixture))]

namespace Cardinal.Tests.Plumbing;

/// <summary>A real RabbitMQ, in a container, shared by every test that needs one.</summary>
public sealed class RabbitMqFixture : IAsyncLifetime {
	private readonly RabbitMqContainer container = new RabbitMqBuilder("rabbitmq:4-management")
		.Build();

	public string ConnectionString => container.GetConnectionString();

	public async ValueTask InitializeAsync() => await container.StartAsync();

	public ValueTask DisposeAsync() => container.DisposeAsync();
}