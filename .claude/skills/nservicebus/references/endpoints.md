# Endpoints

## Contents

- Shared configuration
- A service
- The web app
- Controllers that send messages
- The AppHost
- ServicePulse (0406)

## Shared Configuration

`Cardinal.Plumbing` keeps its name and loses nearly everything in it, so the difference between the episodes is easy to
see.

**0401 doesn't have this class.** Its two endpoints are set up in each `Program.cs`, with as little as possible: the
transport, the management URL, the serialiser and the installers, and NServiceBus's default retries. 0402 introduces
`AddEndpoint`, with retries of our own, when there are four endpoints and a customer waiting for an answer.

```csharp
// src/Cardinal.Plumbing/EndpointExtensions.cs
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Cardinal.Plumbing;

public static class EndpointExtensions {
	extension(IHostApplicationBuilder builder) {
		public void AddEndpoint(
			string name,
			Action<EndpointConfiguration, RoutingSettings>? customise = null
		) {
			var transport = new RabbitMQTransport(
				RoutingTopology.Conventional(QueueType.Quorum),
				builder.Configuration.GetConnectionString("rabbitmq")
					?? throw new InvalidOperationException("Run Cardinal.AppHost, which starts RabbitMQ.")
			);
			// NServiceBus checks how RabbitMQ is set up. Aspire picks the port, so we have to pass it on.
			if (builder.Configuration["RabbitMq:ManagementUrl"] is { } url) {
				transport.ManagementApiConfiguration = new(url);
			}

			var endpoint = new EndpointConfiguration(name);
			var routing = endpoint.UseTransport(transport);
			endpoint.UseSerialization<SystemJsonSerializer>();
			endpoint.SendFailedMessagesTo("error");
			endpoint.EnableInstallers();
			endpoint.Recoverability()
				.Immediate(immediate => immediate.NumberOfRetries(0))
				.Delayed(delayed => delayed.NumberOfRetries(2).TimeIncrease(TimeSpan.FromSeconds(1)));

			customise?.Invoke(endpoint, routing);
			builder.Services.AddNServiceBusEndpoint(endpoint);
		}
	}
}
```

- The serialiser has to be chosen: there's no default.
- `EnableInstallers` creates the queues and tables at startup. It's fine for us. In production, that's usually a
  deployment step with more permissions than the app has; mention it.
- Don't add options that no episode uses.

## A Service

```csharp
// src/Cardinal.VehicleService/Program.cs
using Cardinal.Plumbing;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddHttpClient();
builder.AddEndpoint("Cardinal.VehicleService");
builder.Build().Run();
```

It only publishes, so it has no routes. The three insurers' services share `AddInsurer`, in `Cardinal.Insurers.Common`,
which names each endpoint after its program: `builder.AddEndpoint(builder.Environment.ApplicationName)`.

Because each insurer now has a queue of its own, the purchase saga could send an `ActivatePolicy` command straight to
the right one, with `SendOptions.SetDestination`. Then `PolicyPaidFor` doesn't have to be an event that two of the three
insurers ignore. It's a good improvement to show, but make it a step of its own.

## The Web App

The handlers, the sagas, the outbox and Entity Framework all have to use the same database transaction. NServiceBus
opens it, and the `DbContext` joins in.

```csharp
// src/Cardinal.WebApp/Messaging/DatabaseExtensions.cs
using Cardinal.WebApp.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using NServiceBus.Persistence.Sql;
using NServiceBus.TransactionalSession;

namespace Cardinal.WebApp.Messaging;

public static class DatabaseExtensions {
	extension(EndpointConfiguration endpoint) {
		/// <summary>Keeps this endpoint's sagas and outbox in PostgreSQL.</summary>
		public void UseDatabase(NpgsqlDataSource database) {
			var persistence = endpoint.UsePersistence<SqlPersistence>();
			persistence.SqlDialect<SqlDialect.PostgreSql>().JsonBParameterModifier(
				parameter => ((NpgsqlParameter) parameter).NpgsqlDbType = NpgsqlDbType.Jsonb
			);
			persistence.ConnectionBuilder(database.CreateConnection);
			persistence.EnableTransactionalSession();
			endpoint.EnableOutbox();
		}
	}

	extension(IServiceCollection services) {
		/// <summary>
		/// While we're handling a message, uses NServiceBus's connection and transaction, so that our
		/// changes and our messages are all saved, or none of them are.
		/// </summary>
		public void AddDatabase(NpgsqlDataSource database)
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
}
```

In `Program.cs`:

```csharp
// src/Cardinal.WebApp/Program.cs (part)
var connectionString = builder.Configuration.GetConnectionString("cardinal");
var database = new NpgsqlDataSourceBuilder(connectionString)
	// Some queries run all day, even when there aren't any customers. Don't trace those.
	.ConfigureTracing(
		tracing => tracing.ConfigureCommandFilter(_ => Activity.Current is not null)
	)
	.Build();
builder.Services.AddDatabase(database);
builder.AddEndpoint("Cardinal.WebApp", (endpoint, routing) => {
	endpoint.UseDatabase(database);
	routing.RouteToEndpoint(typeof(LookupVehicle), "Cardinal.VehicleService");
	routing.RouteToEndpoint(typeof(SendEmail), "Cardinal.EmailService");
	routing.RouteToEndpoint(typeof(CheckPayment), "Cardinal.PaymentGateway");
	routing.RouteToEndpoint(typeof(RefundPayment), "Cardinal.PaymentGateway");
});
```

- PostgreSQL needs the `JsonBParameterModifier` line. SQL Server doesn't.
- Particular's samples call `SaveChangesAsync` for you, with `session.OnSaveChanges`. We don't: all our code already
  calls it, and it works the same with or without a message.
- `ProcessedMessage`, `OutboxMessage` and their `DbSet`s stay until 0404, for the conversations that haven't moved. NServiceBus has its own table for both.

## Controllers That Send Messages

There are two ways to do this, and 0403 has both. The first two actions, from 0402, write it out:

```csharp
// src/Cardinal.WebApp/Controllers/HomeController.cs (part)
	[HttpPost]
	public async Task<IActionResult> Index(RegistrationForm form) {
		if (!ModelState.IsValid) return View(form);

		// Start a transaction. Until we commit it, nothing's saved, and nothing's sent.
		await session.Open(new SqlPersistenceOpenSessionOptions {
			// The default is two seconds, and customers are waiting.
			CommitDelayIncrement = TimeSpan.FromMilliseconds(500)
		});

		// Save our own changes in the same transaction.
		var sql = session.SynchronizedStorageSession.SqlPersistenceSession();
		db.Database.SetDbConnection(sql.Connection);
		await db.Database.UseTransactionAsync(sql.Transaction);

		var quoteRequest = new QuoteRequest { Registration = form.Registration! };
		db.QuoteRequests.Add(quoteRequest);
		await session.Send(new LookupVehicle(quoteRequest.Id, quoteRequest.Registration));
		await db.SaveChangesAsync();

		await session.Commit();
		return RedirectToAction("Vehicle", "Quote", new { id = quoteRequest.Id });
	}
```

- Open the session before using the `CardinalDbContext`: EF Core can't change a connection that's in use.
- Without `Commit`, nothing's saved and nothing's sent, and there's no exception.

From the third action onwards, use the attribute from Particular's
[sample](https://docs.particular.net/samples/transactional-session/aspnetcore-webapi/). It opens the session before the
controller is created, so `AddDatabase` gives the `CardinalDbContext` the right connection:

```csharp
// src/Cardinal.WebApp/Messaging/RequiresTransactionalSessionAttribute.cs
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using NServiceBus.TransactionalSession;

namespace Cardinal.WebApp.Messaging;

/// <summary>
/// Saves this action's changes and sends its messages, or, if anything goes wrong, does neither.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class RequiresTransactionalSessionAttribute()
	: TypeFilterAttribute(typeof(TransactionalSessionFilter)) {

	private class TransactionalSessionFilter(ITransactionalSession session) : IAsyncResourceFilter {
		public async Task OnResourceExecutionAsync(
			ResourceExecutingContext context,
			ResourceExecutionDelegate next
		) {
			await session.Open(new SqlPersistenceOpenSessionOptions {
				// The default is two seconds, and customers are waiting.
				CommitDelayIncrement = TimeSpan.FromMilliseconds(500)
			});
			var result = await next();
			if (result.Exception is null) await session.Commit();
		}
	}
}
```

- Put it only on actions that send something. Without it, sending throws "This session has not been opened yet", so
  forgetting it is easy to spot.
- The transaction is open for the whole action. **Don't use it on an action that calls another service, or that catches
  `DbUpdateException`.** After any error, PostgreSQL refuses to do anything else in the same transaction.
- `PurchaseController.Buy` does both. It should save the purchase and create the payment session with no session open.
  Then, in a new scope from `IServiceScopeFactory`, open a session, get a new `CardinalDbContext`, save the payment
  details and send `StartPurchase`. Don't use `IMessageSession` here: if we crash before sending, a customer could pay
  with no saga to notice.
- `QuoteController.Cover` catches `DbUpdateException` too, for double clicks. It can use the attribute, but the double
  click has to be handled some other way. Keep the test for it.
- Commit happens after the action and before the response, so the next page can read what was saved.

## The AppHost

```csharp
// src/Cardinal.AppHost/AppHost.cs (part)
var rabbitmq = builder.AddRabbitMQ("rabbitmq").WithManagementPlugin();
var cardinal = builder.AddPostgres("postgres").AddDatabase("cardinal");

builder.AddDotnetProject("vehicle-service", "../Cardinal.VehicleService")
	.WithReplicas(3)
	.WithReference(rabbitmq)
	.WithEnvironment("RabbitMq__ManagementUrl", rabbitmq.GetEndpoint("management"))
	.WaitFor(rabbitmq);
```

Every endpoint needs the same three RabbitMQ lines, so put them in one local function. Only the web app has
`.WithReference(cardinal).WaitFor(cardinal)`.

## ServicePulse (0406)

Particular's Aspire package starts ServiceControl, its database and ServicePulse. This builds with our version of
Aspire, but **hasn't been run**: the containers are a big download.

```csharp
// src/Cardinal.AppHost/AppHost.cs (part)
var platform = builder.AddParticularPlatform("particular")
	.WithTransportRabbitMQ(RabbitMqRouting.QuorumConventionalRouting, rabbitmq);
platform.AddStorageRavenDB("servicecontrol-db");
platform.AddDefaultComponents();
```

It needs `using Particular.Aspire.Hosting.ServicePlatform.Transport;`. Then, for each endpoint, use
`.WithParticularPlatform(platform).WaitFor(platform)`. It passes on the licence and the RabbitMQ connection string, but
not the management URL, so keep that line.

Each endpoint also has to send its data there. This is the showcase's `ConnectToServicePlatform`:

```csharp
// src/Cardinal.Plumbing/PlatformExtensions.cs
namespace Cardinal.Plumbing;

public static class PlatformExtensions {
	extension(EndpointConfiguration endpoint) {
		/// <summary>Tells ServicePulse what this endpoint is doing.</summary>
		public void UseServicePlatform()
			=> endpoint.ConnectToServicePlatform(new() {
				ErrorQueue = "error",
				Heartbeats = new() { Enabled = true, HeartbeatsQueue = "Particular.ServiceControl" },
				CustomChecks = new() { Enabled = true, CustomChecksQueue = "Particular.ServiceControl" },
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
```

To demonstrate it, break an external service with its failure dashboard, watch the messages arrive in the error queue,
fix the service, and retry them all from ServicePulse. That replaces our `DeadLetters` queue, where nobody was
looking.
