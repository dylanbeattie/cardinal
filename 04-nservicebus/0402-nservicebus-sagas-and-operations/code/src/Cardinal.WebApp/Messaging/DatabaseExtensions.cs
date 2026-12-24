using Cardinal.WebApp.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using NServiceBus.Persistence.Sql;
using NServiceBus.TransactionalSession;

namespace Cardinal.WebApp.Messaging;

public static class DatabaseExtensions {
	/// <summary>Keeps this endpoint's sagas and outbox in PostgreSQL.</summary>
	public static void UseDatabase(this EndpointConfiguration endpoint, NpgsqlDataSource database) {
		var persistence = endpoint.UsePersistence<SqlPersistence>();
		persistence.SqlDialect<SqlDialect.PostgreSql>().JsonBParameterModifier(
			parameter => ((NpgsqlParameter) parameter).NpgsqlDbType = NpgsqlDbType.Jsonb
		);
		persistence.ConnectionBuilder(database.CreateConnection);
		persistence.EnableTransactionalSession();
		endpoint.EnableOutbox();
	}

	/// <summary>
	/// While we're handling a message, uses NServiceBus's connection and transaction, so that our
	/// changes and our messages are all saved, or none of them are.
	/// </summary>
	public static void AddDatabase(this IServiceCollection services, NpgsqlDataSource database)
		=> services.AddScoped(provider => {
			var options = new DbContextOptionsBuilder<CardinalDbContext>();
			var session = provider.GetService<ISqlStorageSession>();
			if (session?.Connection is null) {
				return new CardinalDbContext(options.UseNpgsql(database).Options);
			}
			var db = new CardinalDbContext(options.UseNpgsql(session.Connection).Options);
			db.Database.UseTransaction(session.Transaction);
			return db;
		});
}