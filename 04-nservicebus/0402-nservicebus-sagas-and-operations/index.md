---
title: "0402: NServiceBus Sagas and Operations"
summary: "The payment workflow as an NServiceBus saga, plus the tools for running it in production."
nav_order: 402
parent: "Chapter 4: NServiceBus"
has_children: true
body_class: draft
---

# 0402: NServiceBus Sagas and Operations

The payment workflow as an NServiceBus saga, plus the tools for running it in production.

## What We'll Cover

- Collecting quotes with a saga
- The payment saga, with saga data and correlation
- Saga timeouts: the customer who never pays
- Compensating actions when policy activation fails
- ServiceControl and ServicePulse
- OpenTelemetry support
- Licensing, pricing and support

## The Problem

We've handed over our messaging, but Cardinal still has two long-running jobs of its own. One collects quotes until everybody's answered, or we've run out of time. The other gets a customer from "I'd like to buy this" to "you're insured", or gives them their money back.

We wrote both by hand. They remember where they've got to in our own tables. They need locks, a version number, and a background worker that looks in the database once a second to see if anything's late.

These are both [**sagas**](https://docs.particular.net/nservicebus/sagas/), and NServiceBus has a class for that.

There's another problem, which we've been putting off since 0204. When a message goes to the error queue, who looks at it? What do they do next? So far, the answer has been RabbitMQ's management page, and a lot of patience.

{: .note }

Particular Software sponsors this series. There's more about what that means at the start of [0401](../0401-messaging-with-nservicebus/).

## Step 1: A Saga for the Quotes

This is the simpler of the two, so we'll start here. A saga is started by a message, and handles more messages later. In between, NServiceBus saves its data. We need a message to start it, and another for when it's finished:

{% example code/src/Cardinal.WebApp/Quotes/QuotesMessages.cs %}

And here's the saga:

{% example code/src/Cardinal.WebApp/Quotes/QuotesSaga.cs %}

- `IAmStartedByMessages` says which message starts a new saga. The others only make sense if there is one already.
- `QuotesSagaData` is what it remembers. NServiceBus loads it before each message, and saves it afterwards.
- [`ConfigureHowToFindSaga`](https://docs.particular.net/nservicebus/sagas/message-correlation) says which saga a message belongs to. That's **correlation**. Every answer has the ID of its round, so that's what we use.
- [`RequestTimeout`](https://docs.particular.net/nservicebus/sagas/timeouts) sends a message to our future selves. It's the same as `StopWaitingForQuotes` in 0401, except that NServiceBus knows which saga it's for.
- [`MarkAsComplete`](https://docs.particular.net/nservicebus/sagas/#ending-a-saga) deletes the data. If the timeout arrives after that, NServiceBus ignores it.

There's no lock. Two insurers can still answer at the same moment, but NServiceBus [locks the saga's data](https://docs.particular.net/nservicebus/sagas/concurrency) for us. In 0204, we had to know that we needed that. Here, we'd have to work hard to avoid it.

There's no database either, or no sign of one. The saga doesn't read our tables, write emails or save quotes. It makes decisions, and tells other people about them. That's the best way to keep a saga simple, and it's quick to test.

So somebody else has to do the work. This handler saves each answer:

{% example code/src/Cardinal.WebApp/Quotes/SaveQuoteHandler.cs lines="8-51" %}

It handles the same messages as the saga does. When an endpoint has more than one handler for a message, they all run, in the same transaction. By the time `CompleteRound` goes anywhere, the last quote has been saved.

This one writes to the customer. `WriteEmail` comes from `QuoteAggregator`, and hasn't changed:

{% example code/src/Cardinal.WebApp/Quotes/CompleteRoundHandler.cs lines="8-28" %}

`GetQuotes` is a command, so it needs a route. It goes to the web app, from the web app:

{% example code/src/Cardinal.WebApp/Program.cs lines="29-38" exclude_lines="32" mark_lines="31" %}

Then `Cover` sends it, instead of publishing `QuoteRequested` and setting a deadline. The saga does both of those now:

{% example code/src/Cardinal.WebApp/Controllers/QuoteController.cs lines="190-217" mark_lines="193-194, 212-214" %}

Delete `QuoteAggregator`, `QuoteHandler` and `LockRoundAsync`, along with `AddScoped<QuoteAggregator>()` in `Program.cs`. Take `StopWaitingForQuotes` out of `Deadlines.cs`.

{: .talk }

Looking up a car has a deadline too, and we've left that as an ordinary delayed message. It has one question and one answer, so there's nothing to remember. When does something turn into a saga?

## Step 2: A Saga for the Purchase

Two more messages. One starts the saga, and the other is how it tells everybody what it's decided:

{% example code/src/Cardinal.WebApp/Purchases/PurchaseMessages.cs %}

Throw away everything in `PurchaseSaga.cs`, and start again:

{% example code/src/Cardinal.WebApp/Purchases/PurchaseSaga.cs exclude_lines="20" %}

Read it from the top, and it's the story of a purchase:

- The customer goes to the payment page. We'll check on them in a minute.
- A minute later, if we haven't heard anything, we ask the payment service, and set another timeout. That's how we find the customer who paid and then closed the tab. `PaymentCheckWorker` looked for them once a second, and now nobody has to.
- When they've paid, we tell the insurer, and give it 45 seconds.
- If we hear that the policy is active, we're finished.
- If we don't, we give the money back. That's our **compensating action**. We can't undo a payment, but we can make up for it.

The saga knows that the customer has paid when it has a payment reference. The email to the customer needs that too.

{: .talk }

In 0205, we drew this as a set of states, with arrows between them. Is it easier to follow now, or harder? What would you look at to find out what happens to a purchase that's been cancelled?

### What the Customer Sees

The saga's data belongs to the saga. NServiceBus stores it [as JSON, in a table of its own](https://docs.particular.net/persistence/sql/saga), and deletes it at the end. Our pages can't use that. They still need to show a customer their purchase, today and next week.

So we'll keep our `Purchases` table, but it has a different job. It isn't how we decide what happens next. It's only what we show:

{% example code/src/Cardinal.WebApp/Purchases/UpdatePurchaseHandler.cs lines="9-37" %}

The methods that write the emails have moved here from the old saga.

Messages can arrive in the wrong order. If `Completed` gets here before `Activating`, the customer mustn't go back to "Setting up your policy". The states in our enum are already in the right order, so we can compare them. We also need a lock, in case both arrive at once:

{% example code/src/Cardinal.WebApp/Data/CardinalDbContext.cs lines="19-26" mark_lines="20, 22-24" %}

`Purchase` gets simpler. `NextCheckAt`, `Version` and `MoveTo` can all go.

{: .talk }

We've got two copies of the same facts now, and they can be different for a moment. What did we get for that? Would you let the saga update the table itself?

### Starting It

`Buy` talks to the payment service, and then saves the address of the payment page. Now it also has to start the saga. Those two have to happen together. If we save the address and never start the saga, somebody could pay, and nobody would be watching.

We could put `[SendsMessages]` on it. But that would hold a transaction open for as long as the payment service takes to answer, and it might take a while. We only want the last part to be in a transaction. So we need a session of our own.

Move the code that opens one out of the attribute:

{% example code/src/Cardinal.WebApp/Messaging/SessionExtensions.cs %}

{% example code/src/Cardinal.WebApp/Messaging/SendsMessagesAttribute.cs lines="11-20" mark_lines="17" %}

A session can only be used once, and it has to be open before we ask for a `CardinalDbContext`. This request already has one of those. A new scope gives us a new set of everything:

{% example code/src/Cardinal.WebApp/Controllers/PurchaseController.cs lines="86-117" mark_lines="91-114" %}

{% example code/src/Cardinal.WebApp/Controllers/PurchaseController.cs lines="41-55" mark_lines="44-45" %}

The constructor needs an [`IServiceScopeFactory`](https://learn.microsoft.com/en-us/dotnet/api/microsoft.extensions.dependencyinjection.iservicescopefactory), and `Program.cs` needs a route for `StartPurchase`:

{% example code/src/Cardinal.WebApp/Program.cs lines="29-38" mark_lines="32" %}

Now delete `PaymentChecker`, `PaymentCheckWorker`, and both of their lines in `Program.cs`. `Deadlines.cs` only has two messages left in it, and they're both about cars, so move them next to the handlers that use them:

{% example code/src/Cardinal.WebApp/Handlers/VehicleDeadlines.cs %}

Run it, and buy a policy. Then buy another, and when you've paid, close the tab instead of coming back. The policy turns up in Mailpit about a minute later.

## Step 3: The Policy That Came Too Late

In 0401, we asked what happens if an insurer activates a policy, and its reply takes too long to get here. The customer has a policy, and we've given their money back. We can't fix that in code. Somebody has to ring the insurer. But we can make sure that they know about it.

There are two ways for this to happen. If we've asked for the refund, but it hasn't happened yet, there's still a saga. It logs an error, and carries on with the refund.

If the refund has finished, the saga has gone. NServiceBus [lets us decide](https://docs.particular.net/nservicebus/sagas/saga-not-found) what to do about that:

{% example code/src/Cardinal.WebApp/Purchases/LatePolicyHandler.cs %}

{% example code/src/Cardinal.WebApp/Purchases/PurchaseSaga.cs lines="19-27" %}

It's called for any message that should have had a saga and didn't. Most of those are harmless, such as hearing about the same payment twice. It looks at the `Purchases` table to find out whether this one matters.

{: .talk }

There's one more gap. `StartPurchase` takes about a second to arrive. If a customer could pay in less time than that, `PaymentConfirmed` would get here before there was a saga, and we'd ignore it. What happens next? How long does the customer wait?

## Step 4: What's in the Error Queue?

Particular's other tools are separate programs:

- [**ServiceControl**](https://docs.particular.net/servicecontrol/) reads the error queue, and keeps what it finds in a database. It also collects a copy of every message that worked, and measurements from every endpoint.
- [**ServicePulse**](https://docs.particular.net/servicepulse/) is a web page that shows us all of it.

There's [an Aspire package](https://docs.particular.net/platform/aspire) for the programs, and [an NServiceBus package](https://docs.particular.net/platform/connecting) that connects our endpoints to them:

```powershell
dotnet add src/Cardinal.AppHost package Particular.Aspire.Hosting.ServicePlatform
dotnet add src/Cardinal.Plumbing package NServiceBus.ServicePlatform.Connector
```

{% example code/src/Cardinal.Plumbing/PlatformExtensions.cs %}

{% example code/src/Cardinal.Plumbing/EndpointExtensions.cs lines="33-43" mark_lines="38" %}

- [**Heartbeats**](https://docs.particular.net/monitoring/heartbeats/) say that an endpoint is still running.
- [**Message audit**](https://docs.particular.net/nservicebus/operations/auditing) sends a copy of every message that we handle.
- [**Saga audit**](https://docs.particular.net/nservicebus/sagas/saga-audit) sends a copy of a saga's data each time it changes.
- [**Metrics**](https://docs.particular.net/monitoring/metrics/) are the length of each queue, and how long everything takes.

{: .warning }

A copy of every message means a copy of every customer's name and date of birth, in another database. In 0301, we stopped writing those to our logs. Before you turn on auditing in production, decide how long to keep the copies, and who can read them. NServiceBus can also [encrypt parts of a message](https://docs.particular.net/nservicebus/security/property-encryption).

That's five more containers, so it's off unless we ask for it, like Grafana:

{% example code/src/Cardinal.AppHost/AppHost.cs lines="22-28, 44-68, 83-91" mark_lines="25, 62-66, 84-91" %}

Change `ServicePulse` to `true` in the AppHost's `appsettings.json`:

{% example code/src/Cardinal.AppHost/appsettings.json mark_lines="3" %}

The first time, there's a lot to download. When it's running, open **particular-servicepulse** from the Aspire dashboard. Under **Monitoring**, there's a line for each of our eight endpoints.

Now lose a message. Get some quotes, set Aardvark's server errors to 100% on `http://localhost:5238/failures`, and buy its policy. In ServicePulse, look at [**Failed Messages**](https://docs.particular.net/servicepulse/intro-failed-messages):

- There's one `PolicyPaidFor`, from `Cardinal.QuoteService.Aardvark`.
- Click on it, and there's the exception, the stack trace, the headers, and what was in the message.
- There's a button to retry it.

Fix Aardvark, but don't click the button yet. Wait until the customer has had their refund. *Now* retry it. The message goes back to Aardvark's queue, and it works: it's gone from the list. But there's no policy. `aardvark-quotes` has logged that it was too late, which is what `ActivateBefore` is for.

{: .important }

A retry button is only safe if every handler can cope with a message from an hour ago. Nobody who's retrying a hundred messages at three in the morning is going to read our code first.

{: .talk }

Which of Cardinal's messages would you be happy to retry the next day? `RefundPayment`? `QuoteRequested`? `SendEmail`?

## Step 5: Which Tool Do We Look At?

We've got the Aspire dashboard, Grafana, and now ServicePulse. They overlap, but they answer different questions:

| Question | Where to look |
|---|---|
| Is it working, and how fast? | Grafana, or ServicePulse |
| How many policies have we sold? | Grafana. NServiceBus doesn't know what a policy is |
| What happened to this customer's request? | A trace, in Grafana or the Aspire dashboard |
| Which messages failed, and can we try them again? | ServicePulse |

NServiceBus's telemetry is ordinary OpenTelemetry. We didn't change anything for this episode, and both sagas are in our traces already. We could leave ServicePulse out altogether and still see what's going on. We couldn't retry anything.

0401's dashboard counts the messages that have gone to the error queue. ServicePulse shows us the ones that are still there, and what's in them.

## Licensing, Pricing and Support

We said in 0401 that NServiceBus costs money. This is what to find out before you decide:

- **What we pay for.** Look at [Particular's pricing page](https://particular.net/pricing), and work it out for your own system. It depends on how many endpoints you have, and how many messages they handle in a day. We have eight endpoints. In 0401, making each insurer a separate endpoint was a technical decision. It might also be a financial one.
- **What happens if we stop paying.** NServiceBus logs an error when it starts, and carries on handling messages. Read the licence to find out what you're allowed to do.
- **Development is free**, with a licence from [Particular's website](https://particular.net/license/nservicebus). Without one, there's a trial, and then a red banner in ServicePulse. Don't commit a licence to a public repository.
- **What we get.** Somebody to ring. When our own consumer stopped at two in the morning, that was us. That's hard to put a price on until you've needed it.

{: .talk }

Work out what your own plumbing costs. How many days did it take to write? How many days a year does it take to look after? Who understands it, and what happens when they leave?

## Where We've Got To

| Lines of C# in `src` | 0301 | 0401 | 0402 |
|---|---|---|---|
| `Cardinal.Plumbing` | 607 | 87 | 106 |
| `Cardinal.WebApp` | 1,615 | 1,509 | 1,584 |
| Everything | 3,211 | 2,501 | 2,612 |

The web app got **bigger** again. Splitting each saga into decisions and work means more classes, more messages, and more `using` directives. If all we wanted was less code, we could have stopped after 0401.

What we got is that each piece does less. Neither saga has a lock, a query or an email in it. There are no workers looking for things that are late. And we can test a minute, or an hour, without waiting for it.

Chapter 2 wasn't a waste of time. Nothing in this chapter is a new idea. An endpoint has a consumer, recoverability is a retry, the error queue is a dead letter queue, and a saga is a row with a state in it. When something goes wrong at two in the morning, it helps to know what's underneath.

## Tests

```powershell
dotnet test
```

[`TestableSaga`](https://docs.particular.net/nservicebus/testing/saga-scenario-testing) runs a saga with a clock that we control. `AdvanceTime` moves the clock, and delivers any timeouts on the way:

{% example code/tests/Cardinal.Tests/Purchases/PurchaseSagaTests.cs lines="14-18, 45-58, 92-102" %}

In 0205, those tests had to change `NextCheckAt` in the database, and then run the worker. These don't have a database at all.

What the customer sees is tested separately, with a real PostgreSQL:

{% example code/tests/Cardinal.Tests/Purchases/UpdatePurchaseTests.cs lines="41-53" %}

## Exercise: The Refund That Never Happens

Break the payment service after a customer has paid, while Aardvark's broken too. `RefundPayment` goes to the error queue, and the saga waits for a `PaymentRefunded` that never comes. The customer's page says that we're giving their money back, for ever.

Give the refund a deadline. If it hasn't happened after an hour, send an email to somebody at Cardinal who can sort it out. This isn't in the completed code.

### Hints

- The saga needs another timeout, with a record of its own, and another `IHandleTimeouts`.
- Where does the clock start?
- Do you need to check whether the refund has happened by the time the timeout arrives? What does `MarkAsComplete` do to it?
- `SendEmail` already has a route. Keep the address in configuration.
- Should the saga finish after it's sent the email? What if somebody clicks **Retry** in ServicePulse the next morning?
- The saga asked for a `PaymentCheckDue` at the very beginning. When does it arrive? If your test counts timeouts, it will find that one as well.
- To test it, use `AdvanceTime` twice: once to get to the refund, and once more for the hour. Write another test for a refund that works, to check that nobody gets an email.

## Next

[0501: Messaging with MassTransit](../../05-masstransit/0501-messaging-with-masstransit/). We go back to the code from the end of Chapter 3, and do all of this again with a different library.
