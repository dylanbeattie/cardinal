---
title: "0404: Deleting the Plumbing"
summary: "The last conversation moves to NServiceBus, and we see how much hand-rolled code goes away."
nav_order: 404
parent: "Chapter 4: NServiceBus"
has_children: true
body_class: draft
---

# 0404: Deleting the Plumbing

The last conversation moves to NServiceBus, and we see how much hand-rolled code goes away.

## What We'll Cover

- Moving payments, policies and refunds
- What ends up in the error queue, and why
- Deleting our outbox, our inbox, and nearly everything in `Cardinal.Plumbing`
- NServiceBus's metrics
- Side by side: the hand-rolled code vs the NServiceBus code

## The Problem

We've got two messaging systems, two outboxes and two dead letter queues. The only things that still use ours are the ones that deal with money:

```mermaid
flowchart LR
	W["Web app"] -- "CheckPayment<br>RefundPayment" --> P["Payment gateway"]
	P -- "PaymentConfirmed<br>PaymentNotMade<br>PaymentRefunded" --> W
	W -- "PolicyPaidFor" --> I["Insurers' services"]
	I -- "PolicyActivated<br>PolicyActivationFailed" --> W
```

We left this until last on purpose. If we'd made a mistake with an email, it would have been embarrassing. By now, we've done this three times, and we know how it goes.

The purchase saga stays as it is, in our own code, until 0405. We're changing who carries its messages, not what it does.

{: .note }

Particular Software sponsors this series. There's more about what that means at the start of [0401](../0401-a-first-nservicebus-endpoint/).

Everything in `src` builds after every step here, but we can't buy a policy again until the end of Step 3.

## Step 1: The Payment Gateway

`CheckPaymentHandler` changes like all the others:

{% example code/src/Cardinal.PaymentGateway/CheckPaymentHandler.cs mark_lines="5-7, 10-11, 15" %}

`RefundPayment` has never had a `catch`. If we can't give somebody their money back, that belongs in the error queue:

{% example code/src/Cardinal.PaymentGateway/RefundPaymentHandler.cs mark_lines="5-10" %}

`PaymentClient` doesn't need `Retry`, so its methods only have to do their jobs:

{% example code/src/Cardinal.PaymentGateway/PaymentClient.cs lines="6-23" mark_lines="7-12, 14-23" %}

And `Program.cs` has the endpoint, and a timeout:

{% example code/src/Cardinal.PaymentGateway/Program.cs mark_lines="7-9, 11" %}

## Step 2: Activating a Policy

This has the same timeout as getting a quote, and the same `catch`:

{% example code/src/Cardinal.Insurers.Common/PolicyPaidForHandler.cs mark_lines="6-9, 15-19, 22" %}

Then `AddInsurer` doesn't need `Retry`, or anything from our own messaging. The endpoint was already there:

{% example code/src/Cardinal.Insurers.Common/InsurerExtensions.cs lines="10-18" %}

## Step 3: The Web App

The web app needs two more routes:

{% example code/src/Cardinal.WebApp/Program.cs lines="42-49" mark_lines="47-48" %}

`PurchaseSaga` is still ours, and it makes the same decisions. It just has a `context` to send its messages with:

{% example code/src/Cardinal.WebApp/Purchases/PurchaseSaga.cs lines="14-46, 82-90" mark_lines="18-22, 24-25, 38-43, 82-83, 88" %}

{: .talk }

What if the insurer activates the policy, but its last reply never gets to us? We publish `PolicyActivationFailed`, and the customer has a policy and a refund. That could happen in 0301 too. NServiceBus can't fix it, because it doesn't know what happened at the insurer's end. How would you find out?

NServiceBus will find it, so delete `PurchaseSagaExtensions`, and the line in `Program.cs` that calls it.

The saga's emails go straight to NServiceBus, so there's nothing left for the bridge to do.

`Return` in `PurchaseController` is where a customer comes back to after paying. It gets the attribute from 0403:

{% example code/src/Cardinal.WebApp/Controllers/PurchaseController.cs lines="65-75" mark_lines="66, 71" %}

`PaymentChecker` isn't in a handler or a controller, so it uses `IMessageSession`, as our bridge did. That sends a message at once:

{% example code/src/Cardinal.WebApp/Purchases/PaymentChecker.cs lines="11-32" mark_lines="11-15, 24-25" %}

That's all right here. If saving fails, we ask about the payment twice, and that does no harm.

## Step 4: Delete the Plumbing

This is the good part. Delete all of these:

- From `Cardinal.Plumbing`: `IInbox`, `IMessageBus`, `IMessageHandler`, `MessageConsumer`, `MessageEnvelope`, `MessageTracing`, `PlumbingExtensions`, `PlumbingMetrics`, `RabbitMqConnection`, `RabbitMqMessageBus`, `Retry` and `Topology`.
- From `Cardinal.WebApp`: `OutboxMessage`, `ProcessedMessage`, `Inbox`, `OutboxDispatcher`, `OutboxMessageBus`, and the `NServiceBusBridge` that we only wrote in 0401.
- The lines in the web app's `Program.cs` and `CardinalDbContext` that mention any of those.
- From each insurer's `appsettings.json`, and the payment gateway's: the settings for `Retry`.

And the package that talks to RabbitMQ:

```powershell
dotnet remove src/Cardinal.Plumbing package RabbitMQ.Client
```

What's left in `Cardinal.Plumbing` is the endpoint, its retries, its telemetry, and the circuit breaker.

## Running It

Run it, get some quotes, and buy a policy. It should look just as it did in 0301, apart from that second.

Open RabbitMQ's management page. Leave out the ones for delayed messages, and there are eight queues for our eight endpoints, and one called `error`. `DeadLetters` has gone.

### Break It

Get some quotes from everybody, *then* set Aardvark's server errors to 100%, at `http://localhost:5238/failures`, and buy its policy. A few seconds later, the customer gets their money back.

So what does end up in the error queue? Anything that nobody has a `catch` for, such as a refund that doesn't work. To see one, we have to break two things:

1. Set Aardvark's server errors back to 0%, and get some quotes.
2. Now make Aardvark slow: a 100% chance of a delay, with both the shortest and the longest set to 10,000 milliseconds.
3. Buy Aardvark's policy. Its three tries take nearly half a minute to run out of time.
4. While the page says "Setting up your policy", set the payment service's server errors to 100%, at `http://localhost:5241/failures`.

We can't activate the policy, *or* give the money back. A few seconds after the refund starts, there's a message in `error`. Look at its headers in RabbitMQ. The exception's there, with the name of the queue that it came from.

All of this is what happened in 0301. That's the point: we've changed who does the work, and the customer can't tell.

### Watch It

NServiceBus has been creating our spans since 0401, and we've just deleted the last of our own. That's why we could delete `MessageTracing`:

{% example code/src/Cardinal.Plumbing/TelemetryExtensions.cs lines="14-25" mark_lines="17" %}

NServiceBus has metrics too: how many messages succeed, how many fail, and how long each one waits. Our Grafana dashboard now uses those.

Two things have changed. NServiceBus doesn't measure how many messages are in a queue, so that chart now shows [**critical time**](https://docs.particular.net/monitoring/metrics/definitions#metrics-captured-critical-time), which is how long a message takes from being sent to being handled. And the number at the top counts the messages that have *gone* to the error queue, not the ones that are still there. If somebody deals with one, the number doesn't go down. In 0406, we'll get something better for that.

## Where We've Got To

Here's every line of C# in `src`, including the blank ones:

| | 0301 | 0403 | 0404 |
|---|---|---|---|
| `Cardinal.Plumbing` | 612 | 680 | 172 |
| `Cardinal.WebApp` | 1,629 | 1,716 | 1,542 |
| Everything | 3,244 | 3,374 | 2,670 |

The plumbing is what we wanted to lose, and we've lost most of it. The web app hardly changed. We deleted our outbox and our inbox, but the database setup, the transactional sessions and the lock took up a lot of the space.

The handlers are where it's nicer to work. Each one does its job, and throws an exception if it can't. Only the last try has to think about what happens next.

### What It Costs

- **Money.** NServiceBus is a commercial product. It's free for development. In production, the price depends on how many endpoints you have, and how many messages they handle. Prices change, so look at [Particular's pricing page](https://particular.net/pricing).
- **Two of everything.** For three episodes, we had more code than we started with, and two systems to understand. That was the price of never having a day when nothing worked.
- **A database.** We had to change ours. Most teams already use one that NServiceBus supports.
- **Time.** Messages from a controller take about a second longer to arrive.
- **Knowing when to give up.** NServiceBus tries again for us, but it doesn't tell our handler that it's about to stop. We had to write `IsLastTry` ourselves, and every handler that has bad news for somebody has to remember to use it.
- **Different timing.** Every message gets three tries now. In 0301, the insurers' services had two, and each try waited longer than the one before.
- **Something else to learn.** We knew exactly what our plumbing did, because we wrote it. Now, some of the answers are in somebody else's documentation.

{: .talk }

Is 440 lines of plumbing a lot? It took us four episodes to write, and four more to replace. But we've written it now, and it works. If your team already had it, would you replace it?

## Tests

```powershell
dotnet test
```

The tests for our plumbing and for the bridge have gone, along with the code that they tested. Only the circuit breaker's are left. Testing NServiceBus is somebody else's job.

What's left is about Cardinal. This is what happens when we can't activate a policy:

{% example code/tests/Cardinal.Tests/Services/InsurerTests.cs lines="203-229" %}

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

[0405: NServiceBus Sagas](../0405-nservicebus-sagas/). The purchase saga is still ours, and so is the worker that looks for missing payments. NServiceBus can do those too.
