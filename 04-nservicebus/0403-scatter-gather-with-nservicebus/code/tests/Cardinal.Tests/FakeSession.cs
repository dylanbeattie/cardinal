using System.Data.Common;
using Npgsql;
using NServiceBus.Persistence;
using NServiceBus.Persistence.Sql;
using NServiceBus.TransactionalSession;

namespace Cardinal.Tests;

/// <summary>
/// A session with a real transaction, so nothing's saved without a commit. Its messages go to the
/// fake message bus.
/// </summary>
internal sealed class FakeSession(FakeMessageBus bus, string database)
	: ITransactionalSession, ISynchronizedStorageSession, ISqlStorageSession {

	private readonly NpgsqlConnection connection = new(database);
	private NpgsqlTransaction? transaction;

	public string SessionId => "test";
	public ISynchronizedStorageSession SynchronizedStorageSession => this;
	public DbConnection Connection => connection;
	public DbTransaction Transaction => transaction!;

	public async Task Open(
		OpenSessionOptions options,
		CancellationToken cancellationToken = default
	) {
		await connection.OpenAsync(cancellationToken);
		transaction = await connection.BeginTransactionAsync(cancellationToken);
	}

	public async Task Commit(CancellationToken cancellationToken = default) {
		await transaction!.CommitAsync(cancellationToken);
		await connection.CloseAsync();
	}

	public Task Send(
		object message,
		SendOptions sendOptions,
		CancellationToken cancellationToken = default
	)
		=> bus.Send(message, sendOptions, cancellationToken);

	public Task Publish(
		object message,
		PublishOptions publishOptions,
		CancellationToken cancellationToken = default
	)
		=> bus.Publish(message, publishOptions, cancellationToken);

	public void Dispose() => connection.Dispose();

	public ValueTask DisposeAsync() => connection.DisposeAsync();

	// We don't use the rest of these.
	public Task Send<T>(
		Action<T> messageConstructor,
		SendOptions sendOptions,
		CancellationToken cancellationToken = default
	)
		=> throw new NotSupportedException();

	public Task Publish<T>(
		Action<T> messageConstructor,
		PublishOptions publishOptions,
		CancellationToken cancellationToken = default
	)
		=> throw new NotSupportedException();

	public void OnSaveChanges(Func<ISqlStorageSession, CancellationToken, Task> callback)
		=> throw new NotSupportedException();
}