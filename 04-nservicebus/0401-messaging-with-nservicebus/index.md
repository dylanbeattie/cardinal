---
title: "0401: Messaging with NServiceBus"
summary: "We rebuild Chapter 2's messaging with NServiceBus, and see how much hand-rolled code goes away."
nav_order: 401
parent: "Chapter 4: NServiceBus"
has_children: true
body_class: draft
---

# 0401: Messaging with NServiceBus

We rebuild Chapter 2's messaging with NServiceBus, and see how much hand-rolled code goes away.

{: .important }

Particular Software, who make NServiceBus, paid for this series to be made. That's sponsorship, not editorial control. They can correct facts, but not opinions. This isn't an advertisement: we'll show what NServiceBus costs us, as well as what it saves. The next two chapters do the same job with MassTransit and Brighter, so that you can compare them and decide for yourself.

## What We'll Cover

- Endpoints, messages and handlers
- Commands, events, replies, and publish/subscribe over RabbitMQ
- Recoverability: delayed retries, and the error queue
- The built-in outbox, and idempotency
- Deadlines: what the customer sees when something fails
- Side by side: the hand-rolled code vs the NServiceBus code

## The Problem

Cardinal works. It retries, it survives a crash, it never sends an email about nothing, and we can follow a request through all of it. But look at what we had to write:

| In `Cardinal.Plumbing` | What it does |
|---|---|
| `RabbitMqConnection`, `RabbitMqMessageBus`, `Topology` | Talks to RabbitMQ |
| `MessageEnvelope`, `MessageConsumer`, `IMessageHandler` | Turns bytes into method calls |
| `Retry`, `CircuitBreaker` | Tries again, or doesn't |
| `IInbox`, and an outbox in the web app | Makes sure things happen once |
| `MessageTracing`, `PlumbingMetrics` | Tells us what's going on |

That's 607 lines of C#, and not one of them is about car insurance. We also have to look after them. When RabbitMQ changes, or somebody finds a bug, that's our problem.

[NServiceBus](https://docs.particular.net/nservicebus/) does all of those jobs. It's a library, not a server: RabbitMQ is still there, and our messages still go through it. In this episode we'll swap our plumbing for theirs. The purchase saga stays as it is, in our own code, until 0402.

## Step 1: The Messages

From here until the end of Step 4, the solution won't build. We could run two messaging systems side by side, and move one message at a time. In a real system, that's what we'd do. Here, it's quicker to jump.

`Cardinal.Messages` needs one small package, with nothing in it but interfaces:

```powershell
dotnet add src/Cardinal.Messages package NServiceBus.MessageInterfaces
```

We wrote our own `ICommand` and `IEvent` in 0203. NServiceBus has [the same two](https://docs.particular.net/nservicebus/messaging/messages-events-commands), with the same meanings, so delete ours. Then each file needs `using NServiceBus;`:

{% example code/src/Cardinal.Messages/VehicleMessages.cs mark_lines="1" %}

There's a third one, `IMessage`, for [**replies**](https://docs.particular.net/nservicebus/messaging/reply-to-a-message). An insurer's answer isn't news for anybody who's interested. It goes back to whoever asked:

{% example code/src/Cardinal.Messages/QuoteMessages.cs lines="39-51" mark_lines="48, 51" %}

Four messages have gone: `VehicleLookupFailed`, `VehicleValuationFailed`, `QuoteFailed` and `PolicyActivationFailed`. Our handlers used to catch the last exception, and tell everybody that they'd given up. In NServiceBus, a handler doesn't know which attempt is the last one. It throws an exception, and somebody else decides what to do about it.

So how does the customer find out? We'll stop waiting. We already do that for quotes, because an insurer that's crashed can't send us a `QuoteFailed`. Now we'll do it for everything.

That needs one more change. Once we've stopped waiting for a policy, we'll give the customer their money back. If the insurer activates the policy after that, somebody gets free insurance. So the message says how long it's good for:

{% example code/src/Cardinal.Messages/PurchaseMessages.cs lines="15-28" mark_lines="17-19, 24-25" %}

## Step 2: An Endpoint

```powershell
dotnet remove src/Cardinal.Plumbing package RabbitMQ.Client
dotnet add src/Cardinal.Plumbing package NServiceBus
dotnet add src/Cardinal.Plumbing package NServiceBus.RabbitMQ
```

In NServiceBus, each service is an [**endpoint**](https://docs.particular.net/nservicebus/endpoints/). It has a name, and one queue, with the same name. All of ours are set up the same way, so we'll write that once:

{% example code/src/Cardinal.Plumbing/EndpointExtensions.cs exclude_lines="36" %}

- The [**transport**](https://docs.particular.net/transports/) is RabbitMQ. It could be Azure Service Bus, Amazon SQS or SQL Server, and our handlers wouldn't change.
- [`EnableInstallers`](https://docs.particular.net/nservicebus/operations/installers) creates the queues and exchanges when the program starts. That was our `Topology`.
- [`Recoverability`](https://docs.particular.net/nservicebus/recoverability/) is `Retry`, from 0202. We've asked for the same thing: two more tries, after one second and then two.
- If all three fail, the message goes to a queue called [`error`](https://docs.particular.net/nservicebus/recoverability/configure-error-handling). That's our dead letter queue, except that there's one for the whole system.

NServiceBus finds our [message handlers](https://docs.particular.net/nservicebus/handlers/) by itself, so there's no list of them. It also checks that RabbitMQ is set up properly, by asking its management API. Aspire puts that on a random port, so the AppHost has to pass it on:

{% example code/src/Cardinal.AppHost/AppHost.cs lines="44-60" mark_lines="52" %}

Now the vehicle service. This is the whole of its `Program.cs`:

{% example code/src/Cardinal.VehicleService/Program.cs mark_lines="11-14" %}

And this is its handler:

{% example code/src/Cardinal.VehicleService/LookupVehicleHandler.cs lines="7-36" mark_lines="10-12, 14, 35" %}

`context` is how a handler does anything with messages: it can `Send`, `Publish` or `Reply`. The `try`, the `catch` and the call to `Retry` have gone. If the Vehicle Information Service is down, `ActuallyLookupVehicleAsync` throws an exception, and that's all we have to do.

`Retry` had another job: it gave up on a slow request. NServiceBus doesn't do that. `HttpClient` gives up by itself, but [not for 100 seconds](https://learn.microsoft.com/en-us/dotnet/api/system.net.http.httpclient.timeout), so we've changed that to 4.

{: .talk }

In our version, every kind of message had a queue of its own. Now every kind of message that a service handles shares one. What happens to the quick messages if somebody sends ten thousand slow ones? When would you split a service into two endpoints?

## Step 3: The Other Services

The valuation service, the email service and the payment gateway change in the same way. Each gets shorter:

{% example code/src/Cardinal.ValuationService/VehicleFoundHandler.cs lines="6-15" mark_lines="9, 12-14" %}

{% example code/src/Cardinal.PaymentGateway/RefundPaymentHandler.cs mark_lines="5-10" %}

The quote service is the same program, once for each insurer. Each copy needs its own queue, so each is an endpoint with its own name:

{% example code/src/Cardinal.QuoteService/Program.cs lines="18-21" mark_lines="19" %}

{% example code/src/Cardinal.QuoteService/QuoteRequestedHandler.cs mark_lines="5-6, 8-12, 15-16, 20-26" %}

`Reply` sends the answer back to whichever endpoint published the question. We don't say which, and we don't have to know.

There's a trap in here. Bullfrog takes a few seconds to work out a price, so we keep asking until it's ready. Each of those requests is quick. If Bullfrog never finishes, none of them times out, and we'd ask for ever. `Retry` used to put a stop to that. Now we need a timeout for the whole job.

{: .warning }

When we take away code that did several things, we have to replace all of them. This one only showed up because a test never finished.

The other handler activates a policy. Here's where we check that it's not too late:

{% example code/src/Cardinal.QuoteService/PolicyPaidForHandler.cs mark_lines="7-9, 13-15, 19-22" %}

This message might be late because our service was switched off for an hour, or because somebody found it in the error queue and sent it again. We don't need to know which.

## Step 4: The Web App

The web app is the only endpoint with a database, so it's the only one that can have an outbox. The others don't need one. What they do is safe to do twice.

```powershell
dotnet add src/Cardinal.WebApp package NServiceBus.Persistence.Sql
dotnet add src/Cardinal.WebApp package NServiceBus.Persistence.Sql.TransactionalSession
```

{% example code/src/Cardinal.WebApp/Messaging/DatabaseExtensions.cs %}

NServiceBus keeps its [outbox](https://docs.particular.net/nservicebus/outbox/) in our database, in the same transaction as our own changes. That's the same idea as ours, so it has the same requirement: it has to be able to use our database. It doesn't support SQLite, but it does [support PostgreSQL](https://docs.particular.net/persistence/sql/dialect-postgresql), and we've been using that since 0204.

`UseDatabase` turns on the outbox. When a handler runs, NServiceBus opens a connection and starts a transaction. Anything we send is saved in that transaction, and only goes to RabbitMQ once it's been committed. NServiceBus also saves the ID of the message we're handling, so if it turns up again, it's ignored. That's our outbox and our inbox, in one line.

But it only works if our changes are in the same transaction. That's what `AddDatabase` is for. Inside a handler, it gives us a `CardinalDbContext` that uses NServiceBus's connection. Anywhere else, it gives us an ordinary one.

Then the web app needs to know [where to send its commands](https://docs.particular.net/nservicebus/messaging/routing). An event goes to anybody who's interested, but a command goes to one place, and the sender has to say where:

{% example code/src/Cardinal.WebApp/Program.cs lines="26-38" mark_lines="30-38" %}

Those twelve lines replace seventeen. We don't need `AddMessageHandler` any more, so delete the four files that used it too: `VehicleHandlerExtensions`, `ValuationHandlerExtensions`, `QuoteHandlerExtensions` and `PurchaseSagaExtensions`.

### Controllers

The outbox works inside a handler. A controller isn't a handler: nobody sent it a message. So we have the problem from 0204 again. If we save and then send, a crash in between means that nobody ever looks up the customer's car.

NServiceBus's answer is a [**transactional session**](https://docs.particular.net/nservicebus/transactional-session/). We open it before the action, and commit it afterwards. We've put that in an attribute:

{% example code/src/Cardinal.WebApp/Messaging/SendsMessagesAttribute.cs %}

Now the home page can save the request, and send two messages:

{% example code/src/Cardinal.WebApp/Controllers/HomeController.cs lines="12-32" mark_lines="12-16, 21, 27-29" %}

The first is the same as before. The second is the deadline. It's a message to ourselves, and [it arrives in 15 seconds](https://docs.particular.net/nservicebus/messaging/delayed-delivery):

{% example code/src/Cardinal.WebApp/Messaging/Deadline.cs %}

{% example code/src/Cardinal.WebApp/Messaging/Deadlines.cs %}

When it does, one of two things has happened. Either we've found the car, and there's nothing to do, or we haven't, and we stop waiting:

{% example code/src/Cardinal.WebApp/Handlers/VehicleHandler.cs lines="7-43" mark_lines="8-11, 13-14, 25, 27-30, 32, 36, 39-43" %}

`Lookup` in `QuoteController` does the same as the home page. `ValuationHandler` does the same as this one.

{: .note }

If the car turns up after 15 seconds, we save it, and the customer sees it next time they look. A deadline is when we stop making somebody wait. It isn't when we stop being interested.

{: .talk }

There's a price for all of this. `Commit` sends a message through RabbitMQ to the web app itself. That nearly always gets there before the transaction has finished, so it has to wait and try again. With the default settings, our messages went out about four seconds late. With `CommitDelayIncrement` set to half a second, it's about one. Our own outbox looked every 200 milliseconds. Is a second too long for somebody who's looking at a web page?

### Collecting the Quotes

`QuoteDeadlineWorker` looked once a second for rounds that had taken too long. A message does that job now. `Cover` sends it when it asks for the quotes:

{% example code/src/Cardinal.WebApp/Controllers/QuoteController.cs lines="157-162, 184-191, 209-215" mark_lines="158, 160-161, 188, 191, 210-213" %}

The aggregator has a `context` now, like every handler. It still locks the round, for the same reason as in 0204. NServiceBus handles several messages at once too, and each has its own transaction:

{% example code/src/Cardinal.WebApp/Quotes/QuoteAggregator.cs lines="9-77" mark_lines="19, 21, 23, 46, 48, 52-58, 61-63, 65-67, 69-76" %}

`Cover` needs a lock too, and that's new. When a customer clicks twice, we used to let the second click fail, catch the exception, and carry on. But `[SendsMessages]` has put the whole action in a transaction. In PostgreSQL, once anything fails, that's the end of the transaction, and we can't carry on. So the second click waits for the first:

{% example code/src/Cardinal.WebApp/Data/CardinalDbContext.cs lines="11-17" mark_lines="11-17" %}

There's no `QuoteFailed` any more. An insurer that fails looks just like one that never answers, and the quotes page already knows what to say about those. So does the email, now that a round can count them:

{% example code/src/Cardinal.WebApp/Data/QuoteRound.cs lines="19-29" mark_lines="27-28" %}

The quotes page and the email both say so. Delete `QuoteStatus.Failed`, too.

### The Purchase Saga

`PurchaseSaga` is still ours. Its handlers have a `context` now, and `PolicyActivationFailed` has turned into a deadline:

{% example code/src/Cardinal.WebApp/Purchases/PurchaseSaga.cs lines="36-52, 88-97" mark_lines="40-49, 88-92, 95" %}

The insurer has 30 seconds to activate the policy. After 45, we give the money back. The gap is for a request that had already started when the 30 seconds ran out.

{: .talk }

That's still a guess. What if the insurer activates the policy, and its reply takes a minute to get to us? Then the customer has a policy and a refund. For now, `FindAsync` logs a warning. How would you make sure that somebody reads it?

`PaymentChecker` isn't in a handler or a controller, so it uses [`IMessageSession`](https://docs.particular.net/nservicebus/messaging/send-a-message), which sends a message at once. That's all right here. If saving fails, we ask about the payment twice, and that does no harm.

## Step 5: Delete the Plumbing

This is the good part. Delete all of these:

- From `Cardinal.Messages`: `ICommand` and `IEvent`, if you haven't already.
- From `Cardinal.Plumbing`: `CircuitBreaker`, `IInbox`, `IMessageBus`, `IMessageHandler`, `MessageConsumer`, `MessageEnvelope`, `MessageTracing`, `PlumbingExtensions`, `PlumbingMetrics`, `RabbitMqConnection`, `RabbitMqMessageBus`, `Retry` and `Topology`.
- From `Cardinal.WebApp`: `OutboxMessage`, `ProcessedMessage`, `Inbox`, `OutboxDispatcher`, `OutboxMessageBus` and `QuoteDeadlineWorker`.
- From each service's `appsettings.json`: the settings for `Retry` and `CircuitBreaker`.

It builds again. Run it, get some quotes, and buy a policy. It should look just as it did before, apart from that second.

Open RabbitMQ's management page. There are eight queues for our eight endpoints, and one called `error`. There are 28 more with names like `nsb.v2.delay-level-05`. RabbitMQ can't deliver a message later by itself, so NServiceBus [built something that can](https://docs.particular.net/transports/rabbitmq/delayed-delivery): a message that's due in 45 seconds passes through a few of those on its way.

{: .note }

Once the trial has ended, each program logs an error about a licence when it starts. Everything still works. See [Licensing](#what-it-costs), below.

## Step 6: Break It

Go to Aardvark's failure dashboard, at `http://localhost:5238/failures`, set server errors to 100%, and get some quotes.

- On the Aspire dashboard, `aardvark-quotes` logs that it's going to try again in one second, then two. Then it moves the message to the error queue.
- After 30 seconds, the customer gets an email with two quotes, and a line that says one insurer didn't answer in time.
- In RabbitMQ, there's one message in `error`. Look at its headers. NServiceBus has added the exception, the stack trace, and the name of the queue that it came from.

Now try it with `vehicle-information`, on port 5236. After 15 seconds, the page says that we can't find the car right now, and offers to try again.

Last, get some quotes from everybody, *then* break Aardvark, and buy its policy. After 45 seconds, the customer gets their money back.

These used to be faster. When every try failed, our own version told the customer in about three seconds. We've swapped that for less code, and one rule that covers everything, including a service that isn't running.

{: .talk }

We could have both. A handler could catch the exception and publish `PolicyActivationFailed`, like it used to. NServiceBus also lets us [run some code](https://docs.particular.net/nservicebus/recoverability/subscribing-to-error-notifications) when a message goes to the error queue. Which failures are worth it?

## Step 7: Watch It

NServiceBus [creates its own spans](https://docs.particular.net/nservicebus/operations/opentelemetry), and passes the trace on in its own headers. That's why we could delete `MessageTracing`. We only have to listen:

{% example code/src/Cardinal.Plumbing/TelemetryExtensions.cs lines="14-25" mark_lines="17, 20" %}

By default, though, everybody who receives an **event** starts a new trace, with a link to the old one. That makes sense if one event sets off thousands of things. For us, it cuts a customer's request into a dozen pieces. NServiceBus runs every message through a [pipeline](https://docs.particular.net/nservicebus/pipeline/), and we can [add a step of our own](https://docs.particular.net/nservicebus/pipeline/manipulate-with-behaviors):

{% example code/src/Cardinal.Plumbing/SameTraceBehavior.cs %}

Then register it in `EndpointExtensions`:

{% example code/src/Cardinal.Plumbing/EndpointExtensions.cs lines="33-39" mark_lines="36" %}

NServiceBus has metrics too: how many messages succeed, how many fail, and how long each one waits. Our Grafana dashboard now uses those.

Two things have changed. NServiceBus doesn't measure how many messages are in a queue, so that chart now shows [**critical time**](https://docs.particular.net/monitoring/metrics/definitions#metrics-captured-critical-time), which is how long a message takes from being sent to being handled. And the number at the top counts the messages that have *gone* to the error queue, not the ones that are still there. If somebody deals with one, the number doesn't go down. In 0402, we'll get something better for that.

## Where We've Got To

Here's every line of C# in `src`, including the blank ones:

| | Before | After |
|---|---|---|
| `Cardinal.Plumbing` | 607 | 87 |
| `Cardinal.WebApp` | 1,615 | 1,509 |
| Everything | 3,211 | 2,501 |

The plumbing is what we wanted to lose, and we've lost most of it. The web app hardly changed. We deleted our outbox and our inbox, but the database setup, the session attribute, the locks and the deadlines took up most of the space.

The handlers are where it's nicer to work. Each one does its job, and throws an exception if it can't.

### What It Costs

- **Money.** NServiceBus is a commercial product. It's free for development. In production, the price depends on how many endpoints you have, and how many messages they handle. Prices change, so look at [Particular's pricing page](https://particular.net/pricing).
- **A database.** We had to change ours. Most teams already use one that NServiceBus supports.
- **Time.** Messages from a controller take about a second longer to arrive.
- **The circuit breaker.** There isn't one. When an insurer is down, every message still tries three times. NServiceBus can [slow an endpoint down](https://docs.particular.net/nservicebus/recoverability/) when everything's failing, which is similar, but it isn't the same.
- **Something else to learn.** We knew exactly what our plumbing did, because we wrote it. Now, some of the answers are in somebody else's documentation.

{: .talk }

Is 520 lines of plumbing a lot? It took us four episodes to write. But we've written it now, and it works. If your team already had it, would you replace it?

## Tests

```powershell
dotnet test
```

The tests for our plumbing have gone, along with the plumbing. Testing NServiceBus is somebody else's job.

[`NServiceBus.Testing`](https://docs.particular.net/nservicebus/testing/) has a fake `context` that remembers what a handler did with it. There's no RabbitMQ, and nothing to set up:

{% example code/tests/Cardinal.Tests/Services/InsurerTests.cs lines="198-225" %}

The web app's tests still use a real PostgreSQL. What we do have to test is that we've plugged everything in properly. These use a real RabbitMQ:

{% example code/tests/Cardinal.Tests/Messaging/EndpointTests.cs lines="22-63" %}

## Exercise: Send It to the Right Insurer

When a customer pays, we publish `PolicyPaidFor`, and all three quote services get it. Two of them look at the insurer's name, and ignore it. It's an event, but really we're asking one insurer to do something. That's a command.

Replace it with a command called `ActivatePolicy`, which only goes to the insurer that the customer chose. This isn't in the completed code.

### Hints

- `RouteToEndpoint` in `Program.cs` won't do. It gives each type of message one destination, and this one depends on the quote.
- `SendOptions` has a [`SetDestination`](https://docs.particular.net/nservicebus/messaging/send-a-message) method. `Deadline` is an example of how to use `SendOptions`.
- Each insurer's endpoint has a name that we can work out.
- Which check in the handler can we delete now? Which one do we still need?
- What happens if we add a fourth insurer? What happens if we get its name wrong?
- `FakeMessageBus` keeps messages with a delay in `Later`, and all the others in `Messages`, so `PurchaseSagaTests` only needs the new type.

## Next

[0402: NServiceBus Sagas and Operations](../0402-nservicebus-sagas-and-operations/). The purchase saga is still ours, and so is the worker that looks for missing payments. NServiceBus can do those too. Then we'll look at what's in the error queue, and what to do about it.
