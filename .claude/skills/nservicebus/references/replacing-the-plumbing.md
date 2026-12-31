# Replacing the Plumbing

What happens to each hand-written file from 0205. Line counts are for 0205's finished code; count again before putting
a number on a page.

## What Goes

| 0205 | Lines | NServiceBus |
|---|---|---|
| `Plumbing/Topology.cs` | 95 | The transport's routing topology, and `EnableInstallers` |
| `Plumbing/MessageConsumer.cs` | 96 | The endpoint's message pump |
| `Plumbing/RabbitMqMessageBus.cs`, `RabbitMqConnection.cs` | 79 | The RabbitMQ transport |
| `Plumbing/IMessageBus.cs`, `IMessageHandler.cs`, `MessageEnvelope.cs` | 32 | `context`, `IHandleMessages<T>` and message headers |
| `Plumbing/PlumbingExtensions.cs` | 20 | Assembly scanning |
| `Plumbing/Retry.cs` | 46 | Recoverability, plus `HttpClient.Timeout` |
| `Plumbing/CircuitBreaker.cs` | 67 | Nothing. 0403 and 0404 keep it, and 0405 deletes it |
| `Plumbing/IInbox.cs`, `WebApp/Messaging/Inbox.cs` | 29 | The outbox, which also ignores duplicates |
| `WebApp/Messaging/OutboxMessageBus.cs`, `OutboxDispatcher.cs` | 74 | The outbox, and the transactional session for controllers |
| `WebApp/Quotes/QuoteDeadlineWorker.cs` | 23 | A saga timeout |
| `WebApp/Purchases/PaymentCheckWorker.cs`, `PaymentChecker.cs` | 50 | A saga timeout |

That's about 600 lines. Take off the shared configuration, the database setup and the transactional
sessions that we add. Also gone: `Cardinal.Messages`' own `ICommand` and `IEvent`, the `AddMessageHandler` list in every
`Program.cs`, the web app's four `...Extensions` classes that call it, the `ProcessedMessage` and `OutboxMessage`
entities, and the tests for all of it.

## What Changes

- `Quotes/QuoteAggregator.cs` (114) and `Purchases/PurchaseSaga.cs` (130) become an NServiceBus saga each, plus
  handlers that save data and write emails. This code is about insurance, so most of it stays in some form. Don't
  count it as saved.
- Handlers keep their logic, and lose their retries. They lose their error handling in 0405.

## What Stays

The messages, the insurers' translators, `PaymentClient` apart from its retries, the pages, SignalR, and the external
services.

## What to Tell the Viewer

- **Show the deletion.** End each step by deleting the files it replaces, building, and running the tests.
- **Go in an order that builds at every step, and works at the end of every episode.** Move one conversation at a time.
  Our `IEvent` and `ICommand` go first, in 0401, and our own message bus uses NServiceBus's until 0404 deletes it. Sagas
  are 0405.
- PostgreSQL is already there: 0204 brought it in, along with `LockRoundAsync`. The outbox needs nothing new from the
  database except NServiceBus's own tables.
- Chapter 2's ideas are all still here, under other names. Someone who built a dead letter queue in 0202 knows what the
  error queue is for. Link back.
- NServiceBus names its exchanges and queues differently from ours, so old queues are left behind in RabbitMQ. Aspire's
  container starts empty every time, but mention it for real systems.
- What got harder: fewer places for a breakpoint, a queue shared by several message types, a second database for
  viewers to run, and a licence.

## Where Episode 0301 Fits In

Chapter 4 starts from 0301, so the hand-written trace headers, `MessageTracing` and `PlumbingMetrics` go too. The
business metrics stay.

## How It Turned Out

Lines of C# in `src`, including blank ones. Count again if the code changes, because every page shows some of these.

| | 0301 | 0401 | 0402 | 0403 | 0404 | 0405 | 0406 |
|---|---|---|---|---|---|---|---|
| `Cardinal.Plumbing` | 612 | 607 | 680 | 680 | 172 | 87 | 106 |
| `Cardinal.WebApp` | 1,629 | 1,669 | 1,713 | 1,716 | 1,542 | 1,630 | 1,630 |
| Everything | 3,244 | 3,283 | 3,377 | 3,374 | 2,670 | 2,639 | 2,678 |

It goes up until 0404, because there are two messaging systems. 0405 is about the same size as 0404, though it loses the
circuit breaker and `IsLastTry`: splitting a saga into decisions and work adds classes and messages. The pages say so.
