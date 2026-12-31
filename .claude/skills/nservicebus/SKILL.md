---
name: nservicebus
description: How to write NServiceBus code for Cardinal's chapter 4 (04-nservicebus, episodes 0401 to 0406), in the style of Particular's Loan Broker showcase - endpoints, messages, handlers, sagas, timeouts, retries, outbox, tests, Aspire and ServicePulse. Use whenever writing, reviewing or explaining code or walkthroughs that use NServiceBus, or replacing the hand-written messaging, retries, outbox, inbox or sagas from chapter 2 with NServiceBus.
---

# NServiceBus in Cardinal

Chapter 4 starts from the finished code of `03-observability/0301-opentelemetry-across-messages` and does the same job
with NServiceBus. All six episodes have code: when changing them, treat their code as the best example, ahead of the
samples here. The point is **how much code we can delete**, and how much more of what's left is about car
insurance. Judge every change by that. If a step adds more infrastructure code than it removes, look for a simpler way.

This skill covers only what's specific to NServiceBus. Code style, pages, `{% example %}` and everything else follow
`.claude/CLAUDE.md` and the code folder's `.editorconfig`, as in every other chapter. **Don't copy the showcase's
formatting**: it uses spaces, Allman braces and long lines.

The style comes from Particular's showcase, `D:\Projects\github\Particular\AzureLoanBrokerShowcase` (read-only, and it
might not be on this machine). It's the same problem as ours: ask several companies for a quote, wait a while, use
what comes back.

| Read this | When |
|---|---|
| [references/endpoints.md](references/endpoints.md) | Setting up endpoints, `Program.cs`, the database, controllers that send messages, the AppHost, ServicePulse |
| [references/sagas.md](references/sagas.md) | Writing the quotes saga or the purchase saga |
| [references/testing.md](references/testing.md) | Changing or writing tests |
| [references/replacing-the-plumbing.md](references/replacing-the-plumbing.md) | Planning an episode: what each hand-written file becomes, and what to say about it |

## Decisions

Dylan has decided these:

- **The web app uses PostgreSQL, from 0204 onwards.** 0202 and 0203 use a SQLite file, which NServiceBus's SQL
  persistence doesn't support. Particular's own RabbitMQ and Aspire sample uses PostgreSQL too.
- **A one-second delay when a controller sends a message is fine.** Use the transactional session, so that saving and
  sending happen together. See "Sending From a Controller", below.
- **One conversation at a time.** 0401 moves emails, 0402 cars, 0403 quotes and 0404 purchases. Cardinal works at the end
  of each one, with both messaging systems running. A message type belongs to one system, never both, though a program can
  use both. In 0401 to 0403, `NServiceBusBridge` sends the emails that are still in our own outbox. 0404 deletes it,
  with the rest of the plumbing. 0405 adds the sagas, and 0406 ServicePulse and rate limiting.
- **0401 to 0404 change only the plumbing.** They do what 0301 does, with NServiceBus: no new business behaviour. Handlers
  publish the same `...Failed` events, from a `catch (Exception) when (context.IsLastTry)`. `IsLastTry` is ours, in
  `RetryExtensions`. A failure that's been reported doesn't go to the error queue.
- **0403 and 0404 keep the circuit breaker**, around the call to the insurer. It protects the insurer, and NServiceBus looks
  after messages. An open circuit publishes `QuoteFailed` without a retry.
- **From 0405, the customer finds out about failures from deadlines.** Handlers have no `catch`, and nobody publishes
  `...Failed`. The web app sends itself a delayed message, or a saga requests a timeout, and stops waiting when it
  arrives. `PolicyPaidFor.ActivateBefore` stops a late retry from activating a policy that we've refunded. The circuit
  breaker goes, because there's no `QuoteFailed` for it to publish. None of Particular's documentation shows a delayed
  message used this way outside a saga: that's our own adaptation.
- **ServicePulse throughout.** Don't mention ServiceInsight.

## Packages

These versions build and run together on .NET 11. Check for newer ones when starting an episode, then keep one set for
the whole chapter.

| Package | Version | Goes in |
|---|---|---|
| `NServiceBus.MessageInterfaces` | 1.0.0 | `Cardinal.Messages`, and nothing else from NServiceBus |
| `NServiceBus` | 10.2.11 | `Cardinal.Plumbing` |
| `NServiceBus.RabbitMQ` | 11.2.2 | `Cardinal.Plumbing` |
| `NServiceBus.Persistence.Sql` | 9.1.1 | `Cardinal.WebApp`, **directly**: it generates the SQL scripts for the project's sagas |
| `NServiceBus.Persistence.Sql.TransactionalSession` | 9.1.1 | `Cardinal.WebApp` |
| `Npgsql.EntityFrameworkCore.PostgreSQL` | 11.0.0 | `Cardinal.WebApp` |
| `NServiceBus.Testing` | 11.0.0 | `Cardinal.Tests` (version 11 goes with NServiceBus 10) |
| `NServiceBus.ServicePlatform.Connector` | 4.0.1 | `Cardinal.Plumbing`, in 0406 |
| `Particular.Aspire.Hosting.ServicePlatform` | 1.3.2 | `Cardinal.AppHost`, in 0406 |

Use `builder.Services.AddNServiceBusEndpoint(endpoint)`. Don't add `NServiceBus.Extensions.Hosting`: its
`UseNServiceBus` is deprecated from 10.2, though most samples online still use it.

Everything comes from nuget.org. We don't need the showcase's `nuget.config`, which adds Particular's own feed.

## Messages

- Keep them as positional records in `Cardinal.Messages`. Delete our `ICommand` and `IEvent`, and use NServiceBus's.
  Each file needs `using NServiceBus;`. Projects that reference the full `NServiceBus` package get that automatically.
- `ICommand`: sent, to one endpoint. `IEvent`: published, to any number. `IMessage`: a reply.
- NServiceBus enforces this. Publishing a command, or sending an event, throws.
- The showcase's banks **reply** to `QuoteRequested` with an `IMessage`. From 0405, do the same for `QuoteReceived` and
  `QuoteDeclined` (until then, they're still events): only the endpoint that asked needs the answer. `VehicleFound` stays an event, because the web app and
  the valuation service both want it.
- A message that never leaves an endpoint lives in that endpoint's project, like the showcase's
  `FindBestLoanWithScore`. So does a saga's timeout.
- Keep the `/// <summary>` comments that messages have in 0205.

## Endpoints

- An endpoint is a logical service, with one queue for everything it handles. In 0205, every message type has its own
  queue. Explain the difference; it's a real trade-off, not only tidier.
- Name each endpoint after its project: `Cardinal.WebApp`, `Cardinal.VehicleService`. Copies of the same service share
  the name, and the queue. Each insurer is a separate endpoint, `Cardinal.Insurers.Aardvark`.
- From 0402, all the shared configuration is in one extension method, as in the showcase's `SharedConventions.cs`, with a callback
  for what's different. Each service's `Program.cs` should be a few lines.
- Commands need a route: `routing.RouteToEndpoint(typeof(LookupVehicle), "Cardinal.VehicleService")`, in the
  **sender**. Events and replies don't. A command with no route throws when it's sent, not at startup.
- **Only the web app needs a database.** On RabbitMQ, an endpoint with no sagas and no outbox needs no persistence. The
  showcase gives every endpoint SQL Server and an outbox. We don't: 0205's services have no database either, and what
  they do is safe to repeat.

## Handlers

```csharp
// src/Cardinal.PaymentGateway/RefundPaymentHandler.cs
using Cardinal.Messages;

namespace Cardinal.PaymentGateway;

public class RefundPaymentHandler(PaymentClient payments) : IHandleMessages<RefundPayment> {
	public async Task Handle(RefundPayment message, IMessageHandlerContext context) {
		await payments.RefundAsync(message.SessionId, context.CancellationToken);
		await context.Publish(new PaymentRefunded(message.PurchaseId));
	}
}
```

- One class per message where the work is different. One class for several messages is fine where they do the same
  thing, as `VehicleHandler` does.
- Send, publish and reply with `context`. **Never inject `IMessageSession` into a handler**: its messages escape the
  outbox, and go even if the handler fails.
- Pass `context.CancellationToken` to everything that takes one. `context.Send` and `context.Publish` don't need it.
- NServiceBus finds handlers by itself. There's no `AddMessageHandler` list.
- Handlers aren't in the service collection (new in version 10), so nothing can resolve one. Shared logic goes in a
  service.
- **Let exceptions escape**, except on the last try in 0402 to 0404. That's what makes NServiceBus retry. Return normally only for an answer, such as "that
  isn't a valid registration number".
- Handlers that change the database call `SaveChangesAsync`, as they do in 0205. NServiceBus commits the transaction.
- Use structured logging (`"Looking up {Registration}"`), not the showcase's `$"..."`.

## Retries

The default is 5 immediate retries, then 3 delayed ones after 10, 20 and 30 seconds, with 5 more immediate retries each
time: 24 attempts, over a minute. That's too long for a customer who's watching the page, and longer than our 30-second
quote deadline. 0401 keeps the default, because nobody waits for an email. From 0402, set it in the shared configuration:

- `Immediate(0)` and `Delayed(2)`, going up by a second, gives 3 attempts with gaps of 1 and 2 seconds. That's exactly
  what `Retry` does in 0205. RabbitMQ's delays are whole seconds, so 1 is the minimum.
- `Retry` also gives up on a slow call. NServiceBus doesn't, so set `HttpClient.Timeout`. The default is 100 seconds.
- An error that can't get better goes straight to the error queue: `AddUnrecoverableException<T>()`.
- The circuit breaker has **no exact replacement**. `OnConsecutiveFailures` slows the whole endpoint down to one message
  at a time until something works, but it doesn't fail fast. It would also slow down policy
  activations, which share the insurers' endpoints. 0403 keeps our own breaker instead.
- **0406 uses `OnConsecutiveFailures` for the email service only**, where nobody's waiting. Every attempt that throws
  counts as a failure, including ones that will be retried, so the number has to be more than the 3 tries that one
  message gets. Any handler that returns normally sets the count back to zero. That's why it wouldn't work in 0403's
  insurers' services, which catch the last failure, or in any endpoint that ignores some of its messages.

## Sending From a Controller

Inside a handler, the outbox makes saving and sending a single step. A controller isn't in a handler, so it needs a
transactional session, or it can save without sending.

Dylan wants the **rule of three** here: no abstraction until we've done something three times. In 0402, the home page and
`Lookup` open, join and commit the session in the action, step by step. `Cover`, in 0403, is the third, and introduces Particular's
`[RequiresTransactionalSession]`. Everything after that uses it. Changing the first two is an exercise, so their long
versions stay in the completed code. Both versions are in `references/endpoints.md`.

**It makes messages late.** NServiceBus sends itself a control message before it commits. That nearly always arrives
first, and has to wait. Measured with RabbitMQ, from the request to the reply being saved:

| | Time |
|---|---|
| Transactional session, default settings | 4.1 seconds |
| Transactional session, `CommitDelayIncrement` of 500ms or less | 1.1 seconds |
| `IMessageSession.Send`, after saving | 0.1 seconds, but a crash in between loses the message |

Always set `CommitDelayIncrement`. This is a good `{: .talk }`: our own outbox polls every 200ms, and here it's faster.

## Traps

Nearly all of these happened in testing. The first PostgreSQL one is from how PostgreSQL works.

- **The transport needs RabbitMQ's management API**, and looks for it on port 15672. Aspire and Testcontainers use a
  random port, so the endpoint won't start: "There was a problem accessing the RabbitMQ management API". Give it the
  URL.
- **PostgreSQL gives up on a transaction after any error.** Code that catches `DbUpdateException` and carries on, as
  0205 does for double clicks, fails inside a handler or a `[RequiresTransactionalSession]` action.
- **PostgreSQL's table prefix is limited to 20 characters**, and it defaults to the endpoint's name.
  `Cardinal.WebApp` fits. `Cardinal.Insurers.Aardvark` doesn't: if a service like that ever needs persistence, set
  `persistence.TablePrefix(...)`.
- **`EnsureCreated` does nothing if the database has any tables at all.** NServiceBus creates its own when the app
  starts, so call `EnsureCreated` before `app.Run()`, and never share the web app's database with another endpoint.
- **With monitoring on, an endpoint won't start until ServiceControl's queues exist.** Use `.WaitFor(platform)`.
- **Once the trial has ended, everything still works, but each endpoint logs an error at startup.** Development
  licences are free. Tell viewers. Never commit one: it goes in `%LOCALAPPDATA%\ParticularSoftware\license.xml`, or
  `PARTICULARSOFTWARE_LICENSE`.

More from writing the episodes:

- **Two handlers for the same row can run at once.** 0204 explains this. Outside a saga, lock the row with `FOR UPDATE`, or
  a round with two answers at the same moment is never finished. A saga's data is locked for us.
- **Taking away `Retry` takes away its timeout.** `HttpClient.Timeout` covers one request. Code that polls, such as
  `Bullfrog`, needs a `CancellationTokenSource` for the whole job.
- **An event starts a new trace for everyone who receives it.** `SameTraceBehavior` removes the `StartNewTrace` header,
  so that a request stays in one trace. Delayed retries and timeouts still start new ones, linked to the first.
- **A saga's data goes when it completes.** Pages need a table of their own, and a message that arrives afterwards goes
  to the saga's `ISagaNotFoundHandler`.
- **A controller that calls a slow service shouldn't hold a session open.** Open one in a new scope afterwards, as
  `PurchaseController.StartPurchase` does.
- **NServiceBus scans every assembly in the test folder for handlers.** A test's own endpoint has to exclude the
  services' assemblies, as `EndpointTests` does.
- **`TestableSaga.AdvanceTime` delivers every timeout that's due**, including ones that the saga will ignore.
- **Stopping Mailpit in Aspire doesn't make emails fail.** Aspire's proxy still accepts the connection, so they hang. To
  break email, change `Mail:Port` to 1026 in the email service's `appsettings.json` while it's running.
- **Audit copies whole messages**, with customers' personal data in them. Say so wherever auditing is turned on.

## Not From the Showcase

| In the showcase | In Cardinal |
|---|---|
| Azure Service Bus | RabbitMQ, with the conventional topology and quorum queues |
| NLog | The host's own logging |
| `Environment.GetEnvironmentVariable` | `builder.Configuration` |
| Docker Compose, Prometheus, Grafana, Jaeger | Aspire and its dashboard |
| OpenTelemetry exporters set up for each endpoint | Whatever chapter 3 does, plus `AddSource("NServiceBus.*")` and `AddMeter("NServiceBus.*")`. Instrumentation is on by default |
| `new HttpClient()` in a singleton | `IHttpClientFactory` |
| Random failures inside handlers | The external services' failure dashboards |
| NUnit | xUnit and Shouldly |
| Sagas called `...Policy` | `...Saga`. In this domain, a policy is what the customer buys |
| Always waits for the whole deadline | Finishes when every insurer has answered, as in 0205 |

## Being Fair

Particular sponsors the series, and 0401 says so at the start. Show what NServiceBus costs as well as what it saves: the
licence, the new database, the slower controllers, and the things you can no longer see. Count lines honestly: include
the configuration we add, and don't count code that only moves. Prices and licence terms change, so link to Particular's
page rather than quoting them.
