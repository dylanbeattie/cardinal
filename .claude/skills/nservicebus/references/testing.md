# Testing

xUnit and Shouldly, as in every chapter. `NServiceBus.Testing` replaces `FakeMessageBus`. Keep 0205's scenarios and
names: the same tests passing against much less code is good evidence that we haven't lost anything.

## Handlers

```csharp
// tests/Cardinal.Tests/Services/ExampleHandlerTests.cs
using Cardinal.Messages;
using NServiceBus.Testing;

namespace Cardinal.Tests.Services;

public class ExampleHandlerTests {
	[Fact]
	public async Task PublishesWhatItFound() {
		var context = new TestableMessageHandlerContext();
		await new ExampleHandler().Handle(new(Guid.NewGuid(), "AB12CDE"), context);
		context.FindPublishedMessage<VehicleNotRecognised>().ShouldNotBeNull();
	}

	private class ExampleHandler : IHandleMessages<LookUpVehicle> {
		public Task Handle(LookUpVehicle command, IMessageHandlerContext context)
			=> context.Publish(new VehicleNotRecognised(command.QuoteRequestId));
	}
}
```

There's also `FindSentMessage<T>()`, and `SentMessages`, `PublishedMessages` and `RepliedMessages`. When an external
service is down, the test is that the handler **throws**. NServiceBus does the retrying, so don't test that.

## Sagas

`TestableSaga` keeps the saga's data between messages and has its own clock, so a 30-second deadline takes no time.

```csharp
// tests/Cardinal.Tests/Quotes/QuotesSagaTests.cs
using Cardinal.Messages;
using Cardinal.WebApp.Quotes;
using Microsoft.Extensions.Configuration;
using NServiceBus.Testing;

namespace Cardinal.Tests.Quotes;

public class QuotesSagaTests {
	private static readonly CancellationToken cancel = TestContext.Current.CancellationToken;
	private readonly Guid roundId = Guid.NewGuid();
	private readonly TestableSaga<QuotesSaga, QuotesSagaData> saga = new(
		() => new(new ConfigurationBuilder().Build())
	);

	[Fact]
	public async Task FinishesWhenEveryInsurerHasAnswered() {
		await saga.Handle(StartRound());
		await saga.Handle(Quote("Aardvark"));
		await saga.Handle(Quote("Bullfrog"));
		var last = await saga.Handle(Quote("Capybara"));

		last.Completed.ShouldBeTrue();
		last.FindPublishedMessage<QuotesFinished>().ShouldNotBeNull();
		(await saga.AdvanceTime(TimeSpan.FromMinutes(1), cancellationToken: cancel)).ShouldBeEmpty();
	}

	[Fact]
	public async Task StopsWaitingAtTheDeadline() {
		await saga.Handle(StartRound());
		await saga.Handle(Quote("Aardvark"));

		var results = await saga.AdvanceTime(TimeSpan.FromSeconds(30), cancellationToken: cancel);
		results.ShouldHaveSingleItem().Completed.ShouldBeTrue();
	}

	private QuoteReceived Quote(string insurer) => new(roundId, insurer, "Q-1", 207.52m, 250);

	private GetQuotes StartRound()
		=> new(new(
			roundId,
			new("AB12CDE", "SEAT", "IBIZA", "Petrol", 2012, 1198, 2125),
			new("Ms", "Alex", "Example", new(1985, 6, 15), LicenceType.FullUk, 15),
			new(CoverType.Comprehensive, 5, new(2027, 1, 1))
		));
}
```

## The Web App in Memory

`CardinalApp` runs the real web app, with no RabbitMQ. Three things change from 0205:

1. **Stop NServiceBus from starting.** Its hosted service has a factory and no implementation type, so
   `IsOurBackgroundWork` doesn't find it. There's none of our own background work left, so look for NServiceBus instead:

   ```csharp
   // tests/Cardinal.Tests/CardinalApp.cs (part)
   private static bool IsNServiceBus(ServiceDescriptor service)
   	=> service.ServiceType == typeof(IHostedService)
   		&& service.ImplementationFactory?.Method.DeclaringType?.FullName is { } name
   		&& name.StartsWith("NServiceBus.", StringComparison.Ordinal);
   ```

2. **Replace `ITransactionalSession`.** The testing package has a `TestableMessageSession`, but nothing for
   transactional sessions, so we need this small class. Register it as scoped, after removing the hosted service.

   ```csharp
   // tests/Cardinal.Tests/FakeTransactionalSession.cs
   using NServiceBus.Persistence;
   using NServiceBus.Testing;
   using NServiceBus.TransactionalSession;

   namespace Cardinal.Tests;

   /// <summary>Remembers the messages, and doesn't send them.</summary>
   public sealed class FakeTransactionalSession(TestableMessageSession bus) : ITransactionalSession {
   	public ISynchronizedStorageSession SynchronizedStorageSession
   		=> throw new NotSupportedException();

   	public string SessionId => "test";

   	public Task Open(OpenSessionOptions options, CancellationToken cancel = default)
   		=> Task.CompletedTask;

   	public Task Commit(CancellationToken cancel = default) => Task.CompletedTask;

   	public Task Send(object message, SendOptions options, CancellationToken cancel = default)
   		=> bus.Send(message, options, cancel);

   	public Task Send<T>(Action<T> build, SendOptions options, CancellationToken cancel = default)
   		=> bus.Send(build, options, cancel);

   	public Task Publish(object message, PublishOptions options, CancellationToken cancel = default)
   		=> bus.Publish(message, options, cancel);

   	public Task Publish<T>(
   		Action<T> build,
   		PublishOptions options,
   		CancellationToken cancel = default
   	)
   		=> bus.Publish(build, options, cancel);

   	public void Dispose() {}

   	public ValueTask DisposeAsync() => ValueTask.CompletedTask;
   }
   ```

3. **Use PostgreSQL.** SQLite in memory isn't the database we're running any more. Start one container for all the tests
   with Testcontainers, and give each test its own database. This makes the tests slower and means they all need Docker.
   Measure it, and tell Dylan.

`Receive` gets a handler from the service collection, which no longer works: use
`ActivatorUtilities.CreateInstance<THandler>(services)` and a `TestableMessageHandlerContext`.

## With Real RabbitMQ

A few tests with Testcontainers are enough: that a command reaches its handler, that a failing message ends up in
`error`, and that nothing is sent or saved if a controller fails. Delete the tests of our own plumbing along with the
plumbing. Pass the container's port for 15672 as `RabbitMq:ManagementUrl`, and use an image with the management
plugin, such as `rabbitmq:4-management`.
