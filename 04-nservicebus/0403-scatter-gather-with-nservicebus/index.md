---
title: "0403: Scatter-Gather with NServiceBus"
summary: "We ask three insurers for a quote with NServiceBus, and it tells us when to stop waiting."
nav_order: 403
parent: "Chapter 4: NServiceBus"
has_children: true
body_class: draft
---

# 0403: Scatter-Gather with NServiceBus

We ask three insurers for a quote with NServiceBus, and it tells us when to stop waiting.

## What We'll Cover

- One program that uses two messaging systems
- Circuit breakers and rate limiting, and why we still need our own
- Delayed messages, instead of a background worker
- `[RequiresTransactionalSession]`, and the rule of three
- Locks, and two messages at the same moment

## The Problem

Emails and cars are on NServiceBus. Next is the busiest conversation in Cardinal. `Cover` publishes `QuoteRequested`, three insurers' services hear it, and `QuoteAggregator` collects the answers until it has all of them, or 30 seconds have gone by.

There's a complication. The insurers' services do two jobs: they get quotes, and they activate policies. We're only moving the first. So for this episode, each of those programs uses both messaging systems.

{: .note }

Particular Software sponsors this series. There's more about what that means at the start of [0401](../0401-a-first-nservicebus-endpoint/).

Everything in `src` builds after every step here, but we can't get a quote again until the end of Step 4.

## Step 1: The Insurers

The three insurers' services share `AddInsurer`, so we only have to change that. Each is an endpoint of its own, named after its program, as its queues were before:

{% example code/src/Cardinal.Insurers.Common/InsurerExtensions.cs lines="10-22" mark_lines="18" %}

`QuoteRequested` has gone from the list of our own message handlers, and `PolicyPaidFor` is still there. That's all it takes. Each message belongs to one system, and neither knows about the other.

{% example code/src/Cardinal.Insurers.Common/QuoteRequestedHandler.cs mark_lines="9-12, 15-20, 25-26, 30-36" %}

There's a trap in here. Bullfrog takes a few seconds to work out a price, so we keep asking until it's ready. Each of those requests is quick. If Bullfrog never finishes, none of them times out, and we'd ask for ever. `Retry` used to put a stop to that. Now we need a timeout for the whole job.

{: .warning }

When we take away code that did several things, we have to replace all of them. This one only showed up because a test never finished.

`PolicyPaidForHandler` still uses `Retry`, so that stays, along with its settings.

### Keeping the Circuit Breaker

We've stopped using `Retry` for quotes, but we still use `CircuitBreaker`. They look alike, but they do different jobs. NServiceBus looks after our messages. The circuit breaker looks after Aardvark. If Aardvark is down, there's no point in asking it three times for every customer, and no point in making the customer wait while we do.

An open circuit is the one failure that we don't try again. We know what's going to happen, so we publish `QuoteFailed` straight away.

The breaker used to wrap all of a message's attempts, and count them as one failure. Now NServiceBus is on the outside, so it counts every try. Each customer gets three, so three customers in a row is nine:

{% example code/src/Cardinal.Insurers.Aardvark/appsettings.json lines="18-21" mark_lines="19" %}

Bullfrog and Capybara have the same number in theirs.

NServiceBus has something of its own, called [automatic rate limiting](https://docs.particular.net/nservicebus/recoverability/#automatic-rate-limiting). After a number of failures in a row, the endpoint slows down, and tries one message at a time until something works. That's good when messages can wait. Ours can't, because somebody's watching the page. It would also slow down everything else in the endpoint, including activating a policy that somebody's paid for.

{: .talk }

Which of our other services would be better off with rate limiting than with a circuit breaker? What about sending email?

## Step 2: Knowing When to Stop

`QuoteDeadlineWorker` looked once a second for rounds that had taken too long. NServiceBus can [deliver a message later](https://docs.particular.net/nservicebus/messaging/delayed-delivery), so we don't need a worker. We'll send a message to ourselves, and it arrives at the deadline:

{% example code/src/Cardinal.WebApp/Quotes/StopWaitingForQuotes.cs %}

{% example code/src/Cardinal.WebApp/Messaging/Deadline.cs %}

`Cover` sends it when it asks for the quotes, so we won't need `QuoteDeadlineWorker`, or the `Deadline` in `QuoteRound`. It has a round to save and two messages to send, so it needs a transactional session as well.

## Step 3: The Rule of Three

That's the third time we've needed one, and there's a [rule of three](https://en.wikipedia.org/wiki/Rule_of_three_(computer_programming)): write it once, write it again, and the third time, find a way to stop repeating yourself. By then, we've seen enough examples to know which parts are always the same.

Particular have already done this one. It's an attribute, from their [ASP.NET Core sample](https://docs.particular.net/samples/transactional-session/aspnetcore-webapi/):

{% example code/src/Cardinal.WebApp/Messaging/RequiresTransactionalSessionAttribute.cs %}

It opens the session, runs our action, and commits if nothing went wrong. So where's the code that joins the transaction? This is a [resource filter](https://learn.microsoft.com/en-us/aspnet/core/mvc/controllers/filters#resource-filters), which runs before ASP.NET Core creates the controller. By the time the controller asks for a `CardinalDbContext`, the session's already open, and `AddDatabase` gives it the right connection.

We've made two choices that aren't in the sample. We set `CommitDelayIncrement`, as before. And our actions still call `SaveChangesAsync` themselves, where the sample does it for them during the commit. We'd rather see it.

Now `Cover` only has to say what it needs:

{% example code/src/Cardinal.WebApp/Controllers/QuoteController.cs lines="171-176, 198-205, 223-229" mark_lines="172, 174-175, 202, 205, 224-227" %}

The form in `RetrieveController` sends an email, so it uses the attribute too. That's one fewer for our bridge from 0401 to deal with.

`Cover` needs a lock, and that's new. When a customer clicks twice, we used to let the second click fail, catch the exception, and carry on. But `[RequiresTransactionalSession]` has put the whole action in a transaction. In PostgreSQL, once anything fails, that's the end of the transaction, and we can't carry on. So the second click waits for the first:

{% example code/src/Cardinal.WebApp/Data/CardinalDbContext.cs lines="14-19" mark_lines="14-19" %}

## Step 4: Collecting the Quotes

The aggregator has a `context` now, like every handler. It still locks the round, for the same reason as in 0204. NServiceBus handles several messages at once too, and each has its own transaction:

{% example code/src/Cardinal.WebApp/Quotes/QuoteAggregator.cs lines="10-82" mark_lines="19, 21, 46, 48, 52-58, 61-62, 77-81" %}

`QuoteHandler` gives it the answers, as before, and now the deadline too:

{% example code/src/Cardinal.WebApp/Handlers/QuoteHandler.cs lines="8-37" mark_lines="9-12, 14, 20, 22, 26, 28, 33, 35-37" %}

`QuotesChangedHandler` tells the browser that there's something new. It changes in the same way.

Now delete `QuoteHandlerExtensions` and `QuoteDeadlineWorker`, their lines in `Program.cs` and the one for `QuotesChangedHandler`, and the `Deadline` in `QuoteRound`.

`QuoteAggregator` sends its email with `context.Send`, so that doesn't go through our outbox either. `PurchaseSaga` is the only thing left that uses the bridge.

## Running It

Run it, get some quotes, and buy a policy. On RabbitMQ's management page, each insurer has two queues now, such as `Cardinal.Insurers.Aardvark` and `Cardinal.Insurers.Aardvark.PolicyPaidFor`. The first is NServiceBus's, and the second is ours.

### Break It

Go to Aardvark's failure dashboard, at `http://localhost:5238/failures`, set server errors to 100%, and get some quotes.

- On the Aspire dashboard, `aardvark-quotes` logs that it's going to try again in one second, then two.
- After the third try, the quotes page says that we couldn't get an answer from Aardvark.
- The customer gets an email with two quotes, and a line that says Aardvark didn't answer. We didn't have to wait 30 seconds for the deadline.
- Ask for quotes three more times. By the fourth customer, `aardvark-quotes` has logged that the circuit is open, and Aardvark's answer arrives in about a second.

Set it back to 0%, and wait half a minute. Get some more quotes, and Aardvark's back.

## Where We've Got To

| Conversation | Runs on |
|---|---|
| Emails | NServiceBus |
| Cars | NServiceBus |
| Quotes | NServiceBus |
| Purchases | Our plumbing |

| Lines of C# in `src` | 0301 | 0401 | 0402 | 0403 |
|---|---|---|---|---|
| `Cardinal.Plumbing` | 612 | 607 | 680 | 680 |
| `Cardinal.WebApp` | 1,629 | 1,669 | 1,713 | 1,716 |
| Everything | 3,244 | 3,283 | 3,377 | 3,374 |

This is about as big as it gets. Three of our four conversations have moved, and we haven't been able to delete any of the plumbing, because the last one needs nearly all of it.

{: .talk }

If you were showing this to your manager, it would look as if we'd got nowhere. We've moved three conversations out of four, and there's more code than when we started. What would you measure instead?

## Tests

```powershell
dotnet test
```

The insurers' tests use the fake `context` from 0402. There's no RabbitMQ here, and no insurers either:

{% example code/tests/Cardinal.Tests/Services/InsurerTests.cs lines="222-251" %}

`QuoteAggregatorTests` used to change the deadline in the database, and then run the worker. Now it sends `StopWaitingForQuotes`, and that's easier to read:

{% example code/tests/Cardinal.Tests/Quotes/QuoteAggregatorTests.cs lines="29-38" %}

## Exercise: Use the Attribute Everywhere

The home page and `Lookup` still open and commit their own sessions. Change them both to use `[RequiresTransactionalSession]`. This isn't in the completed code.

### Hints

- Which lines can we delete from each action? Which `using` directive does `HomeController` need now, and which one can go?
- `Send` and `SaveChangesAsync` both stay. Why?
- What gives the `CardinalDbContext` its connection now?
- What's different when somebody types a registration number that isn't valid? Does it matter?
- All of the tests should still pass, and we don't have to change any of them.

## Next

[0404: Deleting the Plumbing](../0404-deleting-the-plumbing/). There's one conversation left. When that's moved, we can find out what we've gained.
