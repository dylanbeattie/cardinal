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
- Commands, events, and publish/subscribe over RabbitMQ
- Recoverability: delayed retries, and the error queue
- The built-in outbox, and idempotency
- The last try: how the customer finds out when something fails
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

[NServiceBus](https://docs.particular.net/nservicebus/) does nearly all of those jobs. It's a library, not a server: RabbitMQ is still there, and our messages still go through it. In this episode we'll swap our plumbing for theirs, and change as little else as we can. Cardinal should do the same things as before, in nearly the same way. The purchase saga stays as it is, in our own code, until 0402. So does the circuit breaker, and we'll see why.

## Step 1: The Messages

From here until the end of Step 4, the solution won't build. We could run two messaging systems side by side, and move one message at a time. In a real system, that's what we'd do. Here, it's quicker to jump.

`Cardinal.Messages` needs one small package, with nothing in it but interfaces:

```powershell
dotnet add src/Cardinal.Messages package NServiceBus.MessageInterfaces
```

We wrote our own `ICommand` and `IEvent` in 0203. NServiceBus has [the same two](https://docs.particular.net/nservicebus/messaging/messages-events-commands), with the same meanings, so delete ours. Then each file needs `using NServiceBus;`:

{% example code/src/Cardinal.Messages/VehicleMessages.cs mark_lines="1" %}

The messages themselves don't change. Every service still says the same things to the others, including when something's gone wrong: `VehicleLookupFailed`, `VehicleValuationFailed`, `QuoteFailed` and `PolicyActivationFailed`.

## Step 2: An Endpoint

```powershell
dotnet remove src/Cardinal.Plumbing package RabbitMQ.Client
dotnet add src/Cardinal.Plumbing package NServiceBus
dotnet add src/Cardinal.Plumbing package NServiceBus.RabbitMQ
```

In NServiceBus, each service is an [**endpoint**](https://docs.particular.net/nservicebus/endpoints/). It has a name, and one queue, with the same name. All of ours are set up the same way, so we'll write that once. First, how many times to try again:

{% example code/src/Cardinal.Plumbing/RetryExtensions.cs %}

We'll need `IsLastTry` in a minute. Then the endpoint:

{% example code/src/Cardinal.Plumbing/EndpointExtensions.cs exclude_lines="38" %}

- The [**transport**](https://docs.particular.net/transports/) is RabbitMQ. It could be Azure Service Bus, Amazon SQS or SQL Server, and our handlers wouldn't change.
- [`EnableInstallers`](https://docs.particular.net/nservicebus/operations/installers) creates the queues and exchanges when the program starts. That was our `Topology`.
- [`Recoverability`](https://docs.particular.net/nservicebus/recoverability/) is `Retry`, from 0202. We've asked for the same thing: two more tries, after one second and then two.
- If all three fail, the message goes to a queue called [`error`](https://docs.particular.net/nservicebus/recoverability/configure-error-handling). That's our dead letter queue, except that there's one for the whole system.

NServiceBus finds our [message handlers](https://docs.particular.net/nservicebus/handlers/) by itself, so there's no list of them. It also checks that RabbitMQ is set up properly, by asking its management API. Aspire puts that on a random port, so the AppHost has to pass it on:

{% example code/src/Cardinal.AppHost/AppHost.cs lines="44-60" mark_lines="52" %}

Now the vehicle service. This is the whole of its `Program.cs`:

{% example code/src/Cardinal.VehicleService/Program.cs mark_lines="11-14" %}

And this is its handler:

{% example code/src/Cardinal.VehicleService/LookupVehicleHandler.cs lines="8-24, 43-44" mark_lines="11-12, 15-17, 22, 43" %}

`context` is how a handler does anything with messages: it can `Send` or `Publish`. The call to `Retry` has gone. If the Vehicle Information Service is down, `ActuallyLookupVehicleAsync` throws an exception. We don't catch it, so NServiceBus does, and gives us the message again a second later.

The third time, we do catch it. NServiceBus won't try again after that, and somebody's waiting for an answer, so we publish `VehicleLookupFailed`, as we did before. NServiceBus doesn't tell a handler which try is its last. But it does count them, in one of the message's [headers](https://docs.particular.net/nservicebus/messaging/headers), and that's what `IsLastTry` looks at.

Once we've published that, we've dealt with the message, so it doesn't go to the error queue. That's how 0301 worked too.

{: .talk }

We could leave the `catch` out. The message would go to the error queue, where somebody could look at it and try it again. But who would tell the customer? In 0402, we'll do it that way, and find another way to tell them.

`Retry` had another job: it gave up on a slow request. NServiceBus doesn't do that. `HttpClient` gives up by itself, but [not for 100 seconds](https://learn.microsoft.com/en-us/dotnet/api/system.net.http.httpclient.timeout), so we've changed that to 4. `Retry` also waited longer each time. Now every try gets the same 4 seconds.

{: .talk }

In our version, every kind of message had a queue of its own. Now every kind of message that a service handles shares one. What happens to the quick messages if somebody sends ten thousand slow ones? When would you split a service into two endpoints?

## Step 3: The Other Services

The valuation service, the email service and the payment gateway change in the same way. Each gets shorter:

{% example code/src/Cardinal.ValuationService/VehicleFoundHandler.cs lines="7-22" mark_lines="10, 13, 16-18, 21" %}

`RefundPayment` has never had a `catch`. If we can't give somebody their money back, that does belong in the error queue:

{% example code/src/Cardinal.PaymentGateway/RefundPaymentHandler.cs mark_lines="5-10" %}

The three insurers' services share `AddInsurer`, so we only have to change that. Each is an endpoint of its own, named after its program, as its queues were before:

{% example code/src/Cardinal.Insurers.Common/InsurerExtensions.cs lines="10-17" mark_lines="16" %}

{% example code/src/Cardinal.Insurers.Common/QuoteRequestedHandler.cs mark_lines="9-12, 15-20, 25-26, 30-36" %}

There's a trap in here. Bullfrog takes a few seconds to work out a price, so we keep asking until it's ready. Each of those requests is quick. If Bullfrog never finishes, none of them times out, and we'd ask for ever. `Retry` used to put a stop to that. Now we need a timeout for the whole job.

{: .warning }

When we take away code that did several things, we have to replace all of them. This one only showed up because a test never finished.

The handler that activates a policy has the same timeout, and the same `catch`:

{% example code/src/Cardinal.Insurers.Common/PolicyPaidForHandler.cs mark_lines="6-9, 15-19, 22" %}

### Keeping the Circuit Breaker

`Retry` has gone, but `CircuitBreaker` is still here. They look alike, but they do different jobs. NServiceBus looks after our messages. The circuit breaker looks after Aardvark. If Aardvark is down, there's no point in asking it three times for every customer, and no point in making the customer wait while we do.

An open circuit is the one failure that we don't try again. We know what's going to happen, so we publish `QuoteFailed` straight away.

The breaker used to wrap all of a message's attempts, and count them as one failure. Now NServiceBus is on the outside, so it counts every try. Each customer gets three, so three customers in a row is nine:

{% example code/src/Cardinal.Insurers.Aardvark/appsettings.json lines="13-17" mark_lines="14" %}

Bullfrog and Capybara have the same number in theirs.

NServiceBus has something of its own, called [automatic rate limiting](https://docs.particular.net/nservicebus/recoverability/#automatic-rate-limiting). After a number of failures in a row, the endpoint slows down, and tries one message at a time until something works. That's good when messages can wait. Ours can't, because somebody's watching the page. It would also slow down everything else in the endpoint, including activating a policy that somebody's paid for.

{: .talk }

Which of our other services would be better off with rate limiting than with a circuit breaker? What about sending email?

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

{% example code/src/Cardinal.WebApp/Program.cs lines="31-49" mark_lines="35-49" %}

Those eighteen lines replace twenty-one. We don't need `AddMessageHandler` any more, so delete the four files that used it too: `VehicleHandlerExtensions`, `ValuationHandlerExtensions`, `QuoteHandlerExtensions` and `PurchaseSagaExtensions`.

### Controllers

The outbox works inside a handler. A controller isn't a handler: nobody sent it a message. So we have the problem from 0204 again. If we save and then send, a crash in between means that nobody ever looks up the customer's car.

NServiceBus's answer is a [**transactional session**](https://docs.particular.net/nservicebus/transactional-session/). We open it, do our work, and commit it. The home page is the first place that needs one:

{% example code/src/Cardinal.WebApp/Controllers/HomeController.cs lines="12-38" mark_lines="12, 20-30, 33, 35-36" %}

1. **Open it.** This starts a transaction in our database.
2. **Join it.** The controller already has a `CardinalDbContext`, and that has its own connection. We give it the session's connection and transaction instead, so that our changes are in there too.
3. **Do the work.** `Send` doesn't send anything yet, and what `SaveChangesAsync` saves isn't permanent yet.
4. **Commit it.** Our changes and our messages are saved together, and then NServiceBus sends the messages.

If anything throws an exception before we get to `Commit`, the transaction is rolled back. There's no `QuoteRequest`, and no message.

{: .warning }

If we forget `Commit`, the same thing happens, and there's no exception to tell us. The customer goes to a page for a request that doesn't exist.

{: .talk }

There's a price for all of this. `Commit` sends a message through RabbitMQ to the web app itself. That nearly always gets there before the transaction has finished, so it has to wait and try again. With the default settings, our messages went out about four seconds late. With `CommitDelayIncrement` set to half a second, it's about one. Our own outbox looked every 200 milliseconds. Is a second too long for somebody who's looking at a web page?

`Lookup` in `QuoteController` sends a message too, so it needs the same steps:

{% example code/src/Cardinal.WebApp/Controllers/QuoteController.cs lines="51-75" mark_lines="54-64, 70, 72-73" %}

We open the session before we look for the request, because we can't change a connection once we've started using it. If we return early, we never commit, and that's fine: there's nothing to save.

That's the same code twice. It's tempting to tidy it up, but we'll leave it for now.

### Handlers

The web app's handlers hardly change at all. They have a new interface, and a `context`:

{% example code/src/Cardinal.WebApp/Handlers/VehicleHandler.cs lines="7-38" mark_lines="8-10, 12, 24, 26, 30, 33, 37" %}

`ValuationHandler` and `QuotesChangedHandler` are the same.

### Collecting the Quotes

`QuoteDeadlineWorker` looked once a second for rounds that had taken too long. NServiceBus can [deliver a message later](https://docs.particular.net/nservicebus/messaging/delayed-delivery), so we don't need a worker. We'll send a message to ourselves, and it arrives at the deadline:

{% example code/src/Cardinal.WebApp/Quotes/StopWaitingForQuotes.cs %}

{% example code/src/Cardinal.WebApp/Messaging/Deadline.cs %}

`Cover` sends it when it asks for the quotes, so `QuoteRound` doesn't need its `Deadline` any more. It has a round to save and two messages to send, so it needs a transactional session as well.

That's the third time, and there's a [rule of three](https://en.wikipedia.org/wiki/Rule_of_three_(computer_programming)): write it once, write it again, and the third time, find a way to stop repeating yourself. By then, we've seen enough examples to know which parts are always the same.

Particular have already done this one. It's an attribute, from their [ASP.NET Core sample](https://docs.particular.net/samples/transactional-session/aspnetcore-webapi/):

{% example code/src/Cardinal.WebApp/Messaging/RequiresTransactionalSessionAttribute.cs %}

It opens the session, runs our action, and commits if nothing went wrong. So where's the code that joins the transaction? This is a [resource filter](https://learn.microsoft.com/en-us/aspnet/core/mvc/controllers/filters#resource-filters), which runs before ASP.NET Core creates the controller. By the time the controller asks for a `CardinalDbContext`, the session's already open, and `AddDatabase` gives it the right connection.

We've made two choices that aren't in the sample. We set `CommitDelayIncrement`, as before. And our actions still call `SaveChangesAsync` themselves, where the sample does it for them during the commit. We'd rather see it.

Now `Cover` only has to say what it needs:

{% example code/src/Cardinal.WebApp/Controllers/QuoteController.cs lines="171-176, 198-205, 223-229" mark_lines="172, 174-175, 202, 205, 224-227" %}

`Return` in `PurchaseController`, and the form in `RetrieveController`, use the attribute too.

The aggregator has a `context` now, like every handler. It still locks the round, for the same reason as in 0204. NServiceBus handles several messages at once too, and each has its own transaction:

{% example code/src/Cardinal.WebApp/Quotes/QuoteAggregator.cs lines="10-82" mark_lines="19, 21, 46, 48, 52-58, 61-62, 77-81" %}

`QuoteHandler` gives it the answers, as before, and now the deadline too:

{% example code/src/Cardinal.WebApp/Handlers/QuoteHandler.cs lines="8-37" mark_lines="9-12, 14, 20, 22, 26, 28, 33, 35-37" %}

`Cover` needs a lock too, and that's new. When a customer clicks twice, we used to let the second click fail, catch the exception, and carry on. But `[RequiresTransactionalSession]` has put the whole action in a transaction. In PostgreSQL, once anything fails, that's the end of the transaction, and we can't carry on. So the second click waits for the first:

{% example code/src/Cardinal.WebApp/Data/CardinalDbContext.cs lines="11-17" mark_lines="11-17" %}

### The Purchase Saga

`PurchaseSaga` is still ours, and it makes the same decisions. It just has a `context` to send its messages with:

{% example code/src/Cardinal.WebApp/Purchases/PurchaseSaga.cs lines="14-46, 82-90" mark_lines="18-22, 24-25, 38-43, 82-83, 88" %}

{: .talk }

What if the insurer activates the policy, but its last reply never gets to us? We publish `PolicyActivationFailed`, and the customer has a policy and a refund. That could happen in 0301 too. NServiceBus can't fix it, because it doesn't know what happened at the insurer's end. How would you find out?

`PaymentChecker` isn't in a handler or a controller, so it uses [`IMessageSession`](https://docs.particular.net/nservicebus/messaging/send-a-message), which sends a message at once. That's all right here. If saving fails, we ask about the payment twice, and that does no harm.

## Step 5: Delete the Plumbing

This is the good part. Delete all of these:

- From `Cardinal.Messages`: `ICommand` and `IEvent`, if you haven't already.
- From `Cardinal.Plumbing`: `IInbox`, `IMessageBus`, `IMessageHandler`, `MessageConsumer`, `MessageEnvelope`, `MessageTracing`, `PlumbingExtensions`, `PlumbingMetrics`, `RabbitMqConnection`, `RabbitMqMessageBus`, `Retry` and `Topology`.
- From `Cardinal.WebApp`: `OutboxMessage`, `ProcessedMessage`, `Inbox`, `OutboxDispatcher`, `OutboxMessageBus` and `QuoteDeadlineWorker`.
- From each service's `appsettings.json`: the settings for `Retry`.

It builds again. Run it, get some quotes, and buy a policy. It should look just as it did before, apart from that second.

Open RabbitMQ's management page. There are eight queues for our eight endpoints, and one called `error`. There are 28 more with names like `nsb.v2.delay-level-05`. RabbitMQ can't deliver a message later by itself, so NServiceBus [built something that can](https://docs.particular.net/transports/rabbitmq/delayed-delivery): a message that's due in 30 seconds passes through a few of those on its way.

{: .note }

Once the trial has ended, each program logs an error about a licence when it starts. Everything still works. See [Licensing](#what-it-costs), below.

## Step 6: Break It

Go to Aardvark's failure dashboard, at `http://localhost:5238/failures`, set server errors to 100%, and get some quotes.

- On the Aspire dashboard, `aardvark-quotes` logs that it's going to try again in one second, then two.
- After the third try, the quotes page says that we couldn't get an answer from Aardvark.
- The customer gets an email with two quotes, and a line that says Aardvark didn't answer. We didn't have to wait 30 seconds for the deadline.
- Ask for quotes three more times. By the fourth customer, `aardvark-quotes` has logged that the circuit is open, and Aardvark's answer arrives in about a second.

Set it back to 0%, and try the same thing with `vehicle-information`, on port 5236. After about four seconds, the page says that we can't find the car right now, and offers to try again.

Next, get some quotes from everybody, *then* break Aardvark, and buy its policy. A few seconds later, the customer gets their money back.

So what does end up in the error queue? Anything that nobody has a `catch` for, such as a refund that doesn't work. To see one, we have to break two things:

1. Set Aardvark's server errors back to 0%, and get some quotes.
2. Now make Aardvark slow: a 100% chance of a delay, with both the shortest and the longest set to 10,000 milliseconds.
3. Buy Aardvark's policy. Its three tries take nearly half a minute to run out of time.
4. While the page says "Setting up your policy", set the payment service's server errors to 100%, at `http://localhost:5241/failures`.

We can't activate the policy, *or* give the money back. A few seconds after the refund starts, there's a message in `error`. Look at its headers in RabbitMQ. NServiceBus has added the exception, the stack trace, and the name of the queue that it came from.

All of this is what happened in 0301. That's the point: we've changed who does the work, and the customer can't tell.

## Step 7: Watch It

NServiceBus [creates its own spans](https://docs.particular.net/nservicebus/operations/opentelemetry), and passes the trace on in its own headers. That's why we could delete `MessageTracing`. We only have to listen:

{% example code/src/Cardinal.Plumbing/TelemetryExtensions.cs lines="14-25" mark_lines="17, 20" %}

By default, though, everybody who receives an **event** starts a new trace, with a link to the old one. That makes sense if one event sets off thousands of things. For us, it cuts a customer's request into a dozen pieces. NServiceBus runs every message through a [pipeline](https://docs.particular.net/nservicebus/pipeline/), and we can [add a step of our own](https://docs.particular.net/nservicebus/pipeline/manipulate-with-behaviors):

{% example code/src/Cardinal.Plumbing/SameTraceBehavior.cs %}

Then register it in `EndpointExtensions`:

{% example code/src/Cardinal.Plumbing/EndpointExtensions.cs lines="33-41" mark_lines="38" %}

NServiceBus has metrics too: how many messages succeed, how many fail, and how long each one waits. Our Grafana dashboard now uses those.

Two things have changed. NServiceBus doesn't measure how many messages are in a queue, so that chart now shows [**critical time**](https://docs.particular.net/monitoring/metrics/definitions#metrics-captured-critical-time), which is how long a message takes from being sent to being handled. And the number at the top counts the messages that have *gone* to the error queue, not the ones that are still there. If somebody deals with one, the number doesn't go down. In 0402, we'll get something better for that.

## Where We've Got To

Here's every line of C# in `src`, including the blank ones:

| | Before | After |
|---|---|---|
| `Cardinal.Plumbing` | 607 | 172 |
| `Cardinal.WebApp` | 1,629 | 1,542 |
| Everything | 3,242 | 2,673 |

The plumbing is what we wanted to lose, and we've lost most of it. The web app hardly changed. We deleted our outbox and our inbox, but the database setup, the transactional sessions and the lock took up a lot of the space.

The handlers are where it's nicer to work. Each one does its job, and throws an exception if it can't. Only the last try has to think about what happens next.

### What It Costs

- **Money.** NServiceBus is a commercial product. It's free for development. In production, the price depends on how many endpoints you have, and how many messages they handle. Prices change, so look at [Particular's pricing page](https://particular.net/pricing).
- **A database.** We had to change ours. Most teams already use one that NServiceBus supports.
- **Time.** Messages from a controller take about a second longer to arrive.
- **Knowing when to give up.** NServiceBus tries again for us, but it doesn't tell our handler that it's about to stop. We had to write `IsLastTry` ourselves, and every handler that has bad news for somebody has to remember to use it.
- **Different timing.** Every message gets three tries now. In 0301, the insurers' services had two, and each try waited longer than the one before.
- **Something else to learn.** We knew exactly what our plumbing did, because we wrote it. Now, some of the answers are in somebody else's documentation.

{: .talk }

Is 435 lines of plumbing a lot? It took us four episodes to write. But we've written it now, and it works. If your team already had it, would you replace it?

## Tests

```powershell
dotnet test
```

The tests for our plumbing have gone, along with the plumbing, except for the circuit breaker's. Testing NServiceBus is somebody else's job.

[`NServiceBus.Testing`](https://docs.particular.net/nservicebus/testing/) has a fake `context` that remembers what a handler did with it. There's no RabbitMQ, and nothing to set up:

{% example code/tests/Cardinal.Tests/Services/InsurerTests.cs lines="203-229" %}

`IsLastTry` in that test puts a header on the message, as NServiceBus would.

The web app's tests still use a real PostgreSQL. What we do have to test is that we've plugged everything in properly. These use a real RabbitMQ, and the last one checks that `IsLastTry` is right about which try is the last:

{% example code/tests/Cardinal.Tests/Messaging/EndpointTests.cs lines="21-59" %}

## Exercise: Use the Attribute Everywhere

The home page and `Lookup` still open and commit their own sessions. Change them both to use `[RequiresTransactionalSession]`. This isn't in the completed code.

### Hints

- Which lines can we delete from each action? Which `using` directive does `HomeController` need now, and which one can go?
- `Send` and `SaveChangesAsync` both stay. Why?
- What gives the `CardinalDbContext` its connection now?
- What's different when somebody types a registration number that isn't valid? Does it matter?
- All of the tests should still pass, and we don't have to change any of them.

## Exercise: Send It to the Right Insurer

When a customer pays, we publish `PolicyPaidFor`, and all three insurers' services get it. Two of them look at the insurer's name, and ignore it. It's an event, but really we're asking one insurer to do something. That's a command.

Replace it with a command called `ActivatePolicy`, which only goes to the insurer that the customer chose. This isn't in the completed code.

### Hints

- `RouteToEndpoint` in `Program.cs` won't do. It gives each type of message one destination, and this one depends on the quote.
- `SendOptions` has a [`SetDestination`](https://docs.particular.net/nservicebus/messaging/send-a-message) method. `Deadline` is an example of how to use `SendOptions`.
- Each insurer's endpoint has a name that we can work out.
- Which check in the handler can we delete now?
- What happens if we add a fourth insurer? What happens if we get its name wrong?
- `FakeMessageBus` keeps messages with a delay in `Later`, and all the others in `Messages`, so `PurchaseSagaTests` only needs the new type.

## Next

[0402: NServiceBus Sagas and Operations](../0402-nservicebus-sagas-and-operations/). The purchase saga is still ours, and so is the worker that looks for missing payments. NServiceBus can do those too. Then we'll look at what's in the error queue, and what to do about it.
