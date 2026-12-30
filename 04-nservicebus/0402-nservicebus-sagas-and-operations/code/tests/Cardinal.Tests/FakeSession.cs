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

	public async Task Open(OpenSessionOptions options, CancellationToken cancel = default) {
		await connection.OpenAsync(cancel);
		transaction = await connection.BeginTransactionAsync(cancel);
	}

	public async Task Commit(CancellationToken cancel = default) {
		await transaction!.CommitAsync(cancel);
		await connection.CloseAsync();
	}

	public Task Send(object message, SendOptions options, CancellationToken cancel = default)
		=> bus.Send(message, options, cancel);

	public Task Publish(object message, PublishOptions options, CancellationToken cancel = default)
		=> bus.Publish(message, options, cancel);

	public void Dispose() => connection.Dispose();

	public ValueTask DisposeAsync() => connection.DisposeAsync();

	// We don't use the rest of these.
	public Task Send<T>(Action<T> build, SendOptions options, CancellationToken cancel = default)
		=> throw new NotSupportedException();

	public Task Publish<T>(Action<T> build, PublishOptions options, CancellationToken cancel)
		=> throw new NotSupportedException();

	public void OnSaveChanges(Func<ISqlStorageSession, CancellationToken, Task> callback)
		=> throw new NotSupportedException();
}