using Cardinal.Tests.Containers;
using Npgsql;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(PostgresFixture))]

namespace Cardinal.Tests.Containers;

/// <summary>
/// A real PostgreSQL, in a container, shared by every test. Each test has a database of its own.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime {
	private static readonly PostgreSqlContainer container = new PostgreSqlBuilder("postgres:18.6")
		.Build();

	/// <summary>A connection string for a new database, which doesn't exist yet.</summary>
	public static string NewDatabase()
		=> new NpgsqlConnectionStringBuilder(container.GetConnectionString()) {
			Database = $"test_{Guid.NewGuid():N}",
			Pooling = false
		}.ConnectionString;

	public async ValueTask InitializeAsync() => await container.StartAsync();

	public ValueTask DisposeAsync() => container.DisposeAsync();
}