---
title: "0405: NServiceBus Sagas"
summary: "Collecting quotes and buying a policy become NServiceBus sagas, with deadlines instead of bad news."
nav_order: 405
parent: "Chapter 4: NServiceBus"
has_children: true
body_class: draft
---

# 0405: NServiceBus Sagas

Collecting quotes and buying a policy become NServiceBus sagas, with deadlines instead of bad news.

## What We'll Cover

- Deadlines: the customer finds out, even if nobody tells us
- Collecting quotes with a saga, and replies
- The payment saga, with saga data and correlation
- Saga timeouts: the customer who never pays
- Compensating actions when policy activation fails

## The Problem

We've handed over our messaging, but Cardinal still has two long-running jobs of its own. One collects quotes until everybody's answered, or we've run out of time. The other gets a customer from "I'd like to buy this" to "you're insured", or gives them their money back.

We wrote both by hand. They remember where they've got to in our own tables. They need locks, a version number, and a background worker that looks in the database once a second to see if anything's late.

These are both [**sagas**](https://docs.particular.net/nservicebus/sagas/), and NServiceBus has a class for that.

They also depend on somebody telling them when something fails. Since 0402, a handler has to notice that it's on its last try, and publish `QuoteFailed` or `PolicyActivationFailed`. If the whole service has stopped, it can't, and the customer who's paid for a policy waits until it's back.

{: .note }

Particular Software sponsors this series. There's more about what that means at the start of [0401](../0401-a-first-nservicebus-endpoint/).

## Step 1: Stop Waiting

We'll start with the car, because it's the simplest. Until now, the vehicle service told us when it had given up. Now we'll decide for ourselves how long we're prepared to wait. We already do that for quotes, with `StopWaitingForQuotes`. These do the same for the car and its value:

{% example code/src/Cardinal.WebApp/Handlers/VehicleDeadlines.cs %}

The home page sends the first one along with the lookup, and it arrives 15 seconds later:

{% example code/src/Cardinal.WebApp/Controllers/HomeController.cs lines="14-46" mark_lines="14-18, 40-41" %}

If you did the exercise in 0403, your `Index` and `Lookup` are shorter than ours. That's fine: the new lines go in the same place.

`Lookup` in `QuoteController` does the same, for a customer who tries again. The number of seconds goes in `appsettings.json`:

{% example code/src/Cardinal.WebApp/appsettings.json lines="11-13" mark_lines="11-13" %}

When the message arrives, one of two things has happened. Either we've found the car, and there's nothing to do, or we haven't, and we stop waiting:

{% example code/src/Cardinal.WebApp/Handlers/VehicleHandler.cs lines="7-15, 25-43" mark_lines="8, 11, 13-14, 27-31, 39-43" %}

`ValuationHandler` does the same with `StopWaitingForValuation`.

Now nobody needs `VehicleLookupFailed` or `VehicleValuationFailed`, so delete them both. The vehicle service and the valuation service don't need their `try` and `catch`, either:

{% example code/src/Cardinal.VehicleService/LookupVehicleHandler.cs lines="7-16" mark_lines="12" %}

If all three tries fail, that exception reaches NServiceBus, and the message goes to the error queue. In 0406, we'll have somewhere better to look at it.

{: .note }

If the car turns up after 15 seconds, we save it, and the customer sees it next time they look. A deadline is when we stop making somebody wait. It isn't when we stop being interested.

{: .talk }

This is slower. In 0402, the customer heard about a failed lookup in about five seconds, and now it's always 15. What we get is one rule that covers everything, including a service that isn't running. Is that a good swap? Could we have both?

## Step 2: A Saga for the Quotes

Of our two long-running jobs, this is the simpler one. A saga is started by a message, and handles more messages later. In between, NServiceBus saves its data. We need a message to start it, and another for when it's finished:

{% example code/src/Cardinal.WebApp/Quotes/QuotesMessages.cs %}

And here's the saga:

{% example code/src/Cardinal.WebApp/Quotes/QuotesSaga.cs %}

- `IAmStartedByMessages` says which message starts a new saga. The others only make sense if there is one already.
- `QuotesSagaData` is what it remembers. NServiceBus loads it before each message, and saves it afterwards.
- [`ConfigureHowToFindSaga`](https://docs.particular.net/nservicebus/sagas/message-correlation) says which saga a message belongs to. That's **correlation**. Every answer has the ID of its round, so that's what we use.
- [`RequestTimeout`](https://docs.particular.net/nservicebus/sagas/timeouts) sends a message to our future selves. It's the same as `StopWaitingForQuotes` in 0403, except that NServiceBus knows which saga it's for.
- [`MarkAsComplete`](https://docs.particular.net/nservicebus/sagas/#ending-a-saga) deletes the data. If the timeout arrives after that, NServiceBus ignores it.

The saga has a deadline of its own, so it doesn't need `QuoteFailed`. Delete that, along with `QuoteStatus.Failed` and the line for it in `_QuoteList.cshtml`. An insurer that fails now looks just like one that never answers.

The other answers change too. They were events, for anybody who's interested, but nobody else is. NServiceBus has a third kind of message, `IMessage`, for [**replies**](https://docs.particular.net/nservicebus/messaging/reply-to-a-message):

{% example code/src/Cardinal.Messages/QuoteMessages.cs lines="39-51" mark_lines="48, 51" %}

`Reply` sends the answer back to whichever endpoint asked the question. We don't say which, and we don't have to know:

{% example code/src/Cardinal.Insurers.Common/QuoteRequestedHandler.cs mark_lines="5, 9-12, 15, 20" %}

The circuit breaker has gone as well: delete `CircuitBreaker`, its settings, its tests, and two lines in `AddInsurer`. It was there to give the customer an answer at once, and it did that with `QuoteFailed`. Without that, an open circuit could only send messages to the error queue faster.

{: .talk }

That isn't free. When Aardvark's down, every customer waits 30 seconds for the other quotes to be final, and we still ask Aardvark three times for each of them. If that mattered to you, how would you put the circuit breaker back? What would it tell the saga?

There's no lock. Two insurers can still answer at the same moment, but NServiceBus [locks the saga's data](https://docs.particular.net/nservicebus/sagas/concurrency) for us. In 0204, we had to know that we needed that. Here, we'd have to work hard to avoid it.

There's no database either, or no sign of one. The saga doesn't read our tables, write emails or save quotes. It makes decisions, and tells other people about them. That's the best way to keep a saga simple, and it's quick to test.

So somebody else has to do the work. This handler saves each answer:

{% example code/src/Cardinal.WebApp/Quotes/SaveQuoteHandler.cs lines="8-51" %}

It handles the same messages as the saga does. When an endpoint has more than one handler for a message, they all run, in the same transaction. By the time `CompleteRound` goes anywhere, the last quote has been saved.

This one writes to the customer. `WriteEmail` comes from `QuoteAggregator`:

{% example code/src/Cardinal.WebApp/Quotes/CompleteRoundHandler.cs lines="8-28" %}

We can't name the insurers that failed any more, but we can count the ones that never answered. The email says how many:

{% example code/src/Cardinal.WebApp/Data/QuoteRound.cs lines="19-28" mark_lines="27-28" %}

`GetQuotes` is a command, so it needs a route. It goes to the web app, from the web app:

{% example code/src/Cardinal.WebApp/Program.cs lines="40-48" exclude_lines="43" mark_lines="42" %}

Then `Cover` sends it, instead of publishing `QuoteRequested` and setting a deadline. The saga does both of those now:

{% example code/src/Cardinal.WebApp/Controllers/QuoteController.cs lines="206-233" mark_lines="209-210, 228-230" %}

Delete `QuoteAggregator`, `QuoteHandler` and `LockRoundAsync`, along with `AddScoped<QuoteAggregator>()` in `Program.cs`. `StopWaitingForQuotes` can go too.

{: .talk }

Looking up a car has a deadline too, and that's still an ordinary delayed message. It has one question and one answer, so there's nothing to remember. When does something turn into a saga?

## Step 3: A Saga for the Purchase

This saga has a deadline as well, so `PolicyActivationFailed` can go. But this one needs more care. Once we've stopped waiting for a policy, we'll give the customer their money back. If the insurer activates the policy after that, somebody gets free insurance. So the message says how long it's good for:

{% example code/src/Cardinal.Messages/PurchaseMessages.cs lines="15-26" mark_lines="17-19, 24-25" %}

And the handler checks:

{% example code/src/Cardinal.Insurers.Common/PolicyPaidForHandler.cs mark_lines="2, 6-9, 14-16, 19-22" %}

This message might be late because our service was switched off for an hour, or because somebody found it in the error queue and sent it again. We don't need to know which.

The insurer has 30 seconds to activate the policy. After 45, we give the money back. The gap is for a request that had already started when the 30 seconds ran out.

That was the last `IsLastTry`, so delete `RetryExtensions`, and put the number back where it's used:

{% example code/src/Cardinal.Plumbing/EndpointExtensions.cs lines="33-36" mark_lines="35" %}

Now the saga needs two more messages. One starts the saga, and the other is how it tells everybody what it's decided:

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

{% example code/src/Cardinal.WebApp/Purchases/UpdatePurchaseHandler.cs lines="9-39" %}

The methods that write the emails have moved here from the old saga.

Messages can arrive in the wrong order. If `Completed` gets here before `Activating`, the customer mustn't go back to "Setting up your policy". The states in our enum are already in the right order, so we can compare them. We also need a lock, in case both arrive at once:

{% example code/src/Cardinal.WebApp/Data/CardinalDbContext.cs lines="19-26" mark_lines="20, 22-24" %}

`Purchase` gets simpler. `NextCheckAt`, `Version` and `MoveTo` can all go.

{: .talk }

We've got two copies of the same facts now, and they can be different for a moment. What did we get for that? Would you let the saga update the table itself?

### Starting It

`Buy` talks to the payment service, and then saves the address of the payment page. Now it also has to start the saga. Those two have to happen together. If we save the address and never start the saga, somebody could pay, and nobody would be watching.

We could put `[RequiresTransactionalSession]` on it. But that would hold a transaction open for as long as the payment service takes to answer, and it might take a while. We only want the last part to be in a transaction. So we need a session of our own.

Move the code that opens one out of the attribute:

{% example code/src/Cardinal.WebApp/Messaging/SessionExtensions.cs %}

{% example code/src/Cardinal.WebApp/Messaging/RequiresTransactionalSessionAttribute.cs lines="14-23" mark_lines="19" %}

A session can only be used once, and it has to be open before we ask for a `CardinalDbContext`. This request already has one of those. A new scope gives us a new set of everything:

{% example code/src/Cardinal.WebApp/Controllers/PurchaseController.cs lines="86-117" mark_lines="91-114" %}

{% example code/src/Cardinal.WebApp/Controllers/PurchaseController.cs lines="41-55" mark_lines="44-45" %}

The constructor needs an [`IServiceScopeFactory`](https://learn.microsoft.com/en-us/dotnet/api/microsoft.extensions.dependencyinjection.iservicescopefactory), and `Program.cs` needs a route for `StartPurchase`:

{% example code/src/Cardinal.WebApp/Program.cs lines="40-48" mark_lines="43" %}

Now delete `PaymentChecker`, `PaymentCheckWorker`, and both of their lines in `Program.cs`.

Run it, and buy a policy. Then buy another, and when you've paid, close the tab instead of coming back. The policy turns up in Mailpit about a minute later.

## Step 4: The Policy That Came Too Late

In 0404, we asked what happens if an insurer activates a policy, and its reply never gets here. It can also get here too late. The customer has a policy, and we've given their money back. We can't fix that in code. Somebody has to ring the insurer. But we can make sure that they know about it.

There are two ways for this to happen. If we've asked for the refund, but it hasn't happened yet, there's still a saga. It logs an error, and carries on with the refund.

If the refund has finished, the saga has gone. NServiceBus [lets us decide](https://docs.particular.net/nservicebus/sagas/saga-not-found) what to do about that:

{% example code/src/Cardinal.WebApp/Purchases/LatePolicyHandler.cs %}

{% example code/src/Cardinal.WebApp/Purchases/PurchaseSaga.cs lines="19-27" %}

It's called for any message that should have had a saga and didn't. Most of those are harmless, such as hearing about the same payment twice. It looks at the `Purchases` table to find out whether this one matters.

{: .talk }

There's one more gap. `StartPurchase` takes about a second to arrive. If a customer could pay in less time than that, `PaymentConfirmed` would get here before there was a saga, and we'd ignore it. What happens next? How long does the customer wait?

## Where We've Got To

| Lines of C# in `src` | 0301 | 0404 | 0405 |
|---|---|---|---|
| `Cardinal.Plumbing` | 612 | 172 | 87 |
| `Cardinal.WebApp` | 1,629 | 1,542 | 1,630 |
| Everything | 3,244 | 2,670 | 2,639 |

We've written about as much code as we've deleted, and the web app got **bigger** again. Splitting each saga into decisions and work means more classes, more messages, and more `using` directives. If all we wanted was less code, we could have stopped after 0404.

What we got is that each piece does less. Neither saga has a lock, a query or an email in it. There are no workers looking for things that are late. And we can test a minute, or an hour, without waiting for it.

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
- Should the saga finish after it's sent the email? What if somebody takes `RefundPayment` out of the error queue the next morning, and tries it again?
- The saga asked for a `PaymentCheckDue` at the very beginning. When does it arrive? If your test counts timeouts, it will find that one as well.
- To test it, use `AdvanceTime` twice: once to get to the refund, and once more for the hour. Write another test for a refund that works, to check that nobody gets an email.

## Next

[0406: NServiceBus in Production](../0406-nservicebus-in-production/). Handlers don't catch their exceptions any more, so everything that fails goes to the error queue. Then what?
