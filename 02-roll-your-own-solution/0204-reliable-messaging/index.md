---
title: "0204: Reliable Messaging"
summary: "Messages get lost, duplicated and stuck. We fix each of these by hand, then count how much code it took."
nav_order: 204
parent: "Chapter 2: Roll Your Own"
has_children: true
body_class: draft
---

# 0204: Reliable Messaging

Messages get lost, duplicated and stuck. We fix each of these by hand, then count how much code it took.

## What We'll Cover

- Moving to PostgreSQL, and why our database has to be ready for more than one thing at once
- The transactional outbox: saving state and sending messages without losing either
- At-least-once delivery, and why it means duplicates
- The idempotent consumer: handling the same message twice, safely
- Poison messages and dead-letter queues
- The circuit breaker: backing off from an insurer that's down
- Counting the cost: how much of our code is now plumbing, not insurance

## The Problem

Our system works whenever nothing goes wrong. Here are two lines from `HomeController`:

```csharp
await db.SaveChangesAsync();
await bus.SendAsync(new LookupVehicle(quoteRequest.Id, quoteRequest.Registration));
```

If the web app stops after the first line, or RabbitMQ isn't there, we've saved a customer and never sent the message. That's 0201's lost customer again. If we swap them, we could send a message about a customer we never saved. There's no order that's right.

Now the other end. Here's what our consumer does:

1. Handle the message.
2. Tell RabbitMQ we've finished with it.

If the program stops between the two, RabbitMQ gives the message to somebody else, and it's handled twice. If we swap those, a crash means it's never handled at all.

So we have to choose. **At most once** means that messages can be lost. [**At least once**](https://www.rabbitmq.com/docs/reliability) means that they can be repeated. Nobody can offer us "exactly once", because no broker can see inside our database, and no database can see inside the broker.

We'll choose at least once, then make sure that a repeated message does no harm. A duplicate can be recognised and ignored. A lost message is just gone.

{: .talk }

Which of Cardinal's messages could we afford to lose? Which could we afford to handle twice?

## Step 1: A Bigger Database

Nearly everything in this episode depends on our database. We're going to use [transactions](https://learn.microsoft.com/en-us/ef/core/saving/transactions) much more, and there'll be more programs, handlers and background workers all wanting to use it at once.

SQLite has been a good choice so far, because there's nothing to install. But it's one file, on one computer, and [only one thing can write to it at a time](https://www.sqlite.org/whentouse.html). Everybody else waits. We could never run a second copy of the web app on another server. And one of the frameworks we'll meet later, NServiceBus, can't use it at all.

So we'll move to [PostgreSQL](https://www.postgresql.org/). It's free, it's a real database server, and Aspire can run it for us. This change has nothing to do with messages, so we'll do it first, on its own:

```powershell
dotnet remove src/Cardinal.WebApp package Microsoft.EntityFrameworkCore.Sqlite
dotnet add src/Cardinal.WebApp package Npgsql.EntityFrameworkCore.PostgreSQL
dotnet add src/Cardinal.AppHost package Aspire.Hosting.PostgreSQL
```

Aspire runs it in a container, like RabbitMQ, and gives the web app its address:

{% example code/src/Cardinal.AppHost/AppHost.cs lines="16-27" mark_lines="17, 25-27" %}

In the web app's `Program.cs`, change `UseSqlite` to [`UseNpgsql`](https://www.npgsql.org/efcore/), and use the name that we gave the database in the AppHost:

{% example code/src/Cardinal.WebApp/Program.cs lines="28-31" mark_lines="29-30" %}

Entity Framework does the rest. None of our queries have to change.

Then delete `ConnectionStrings` from the web app's `appsettings.json`, the database from its `.gitignore`, and any `cardinal.db` that's still lying around. Run it. Nothing looks any different, and that's the idea.

{: .note }

`EnsureCreated` still can't change a database that already exists. But we haven't given the container anywhere to keep its data, so it starts empty whenever we start the AppHost. When we add a table or a column, stop the AppHost and start it again. Restarting the web app on its own won't lose anybody.

{: .talk }

We've got one more thing to run, to look after and to back up. What would have to be true for SQLite to be the right choice for a real website?

## Step 2: The Outbox

We can't save to the database and send to RabbitMQ in one transaction. But we can save two things to the *database* in one transaction. So we'll save the message there too, next to the data it's about, and send it afterwards. That's a [**transactional outbox**](https://microservices.io/patterns/data/transactional-outbox.html).

```mermaid
flowchart LR
  subgraph T[One transaction]
    Q[Quote request]
    O[Outbox message]
  end
  O --> D[Dispatcher] --> R[RabbitMQ]
```

### Split Writing From Sending

At the moment, `RabbitMqMessageBus` turns a message into JSON and sends it, all in one go. We need to do those at different times, so we need something to keep in between:

{% example code/src/Cardinal.Plumbing/MessageEnvelope.cs %}

The envelope has the message's ID. If we send the same envelope twice, both copies have the same ID, and that's going to matter.

Now the bus can send an envelope, wherever it came from:

{% example code/src/Cardinal.Plumbing/RabbitMqMessageBus.cs mark_lines="1, 14-15, 17-18, 20, 23-24, 28-51" %}

An envelope knows the name of its message, but not its C# type. So in `Topology`, change each `Type` parameter to a `string`, and use it instead of `command.Name` and `@event.Name`. `MessageConsumer` passes the name:

{% example code/src/Cardinal.Plumbing/MessageConsumer.cs lines="37-44" mark_lines="40, 44" %}

And we need to be able to ask for the RabbitMQ bus itself, in `PlumbingExtensions`:

{% example code/src/Cardinal.Plumbing/PlumbingExtensions.cs lines="7-12" mark_lines="10-12" %}

### Save the Message

The outbox is a table:

{% example code/src/Cardinal.WebApp/Data/OutboxMessage.cs %}

{% example code/src/Cardinal.WebApp/Data/CardinalDbContext.cs lines="10" mark_lines="10" %}

And here's a message bus that doesn't send anything. Create a `Messaging` folder:

{% example code/src/Cardinal.WebApp/Messaging/OutboxMessageBus.cs %}

It uses the same `DbContext` as the code that calls it. It adds a row, and **doesn't save it**. The next `SaveChangesAsync` saves everything at once: the customer and the message, or neither.

### Send It Later

A background worker looks for messages, sends them, and deletes them:

{% example code/src/Cardinal.WebApp/Messaging/OutboxDispatcher.cs %}

If RabbitMQ isn't there, the messages stay in the table until it is. An empty table is a healthy one.

We never change a message, so there's no reason for Entity Framework to keep track of it. [`AsNoTracking`](https://learn.microsoft.com/en-us/ef/core/querying/tracking) reads the messages and forgets about them, and [`ExecuteDeleteAsync`](https://learn.microsoft.com/en-us/ef/core/saving/execute-insert-update-delete) goes straight to the database. If something else has already deleted the message, `ExecuteDeleteAsync` deletes nothing and carries on, where `SaveChangesAsync` would throw an exception.

Read the comment in the middle. We've moved the gap between two systems, but we haven't got rid of it. If we crash there, the message is sent again. That's at least once.

In `Program.cs`, tell the web app to use the outbox. The last registration of `IMessageBus` wins, so this has to come after `AddMessaging`:

{% example code/src/Cardinal.WebApp/Program.cs lines="6, 18, 20-21" mark_lines="6, 20-21" %}

### Change the Order

Sending a message now means adding it to the `DbContext`, so it has to come *before* we save. In `HomeController`:

{% example code/src/Cardinal.WebApp/Controllers/HomeController.cs lines="20-23" mark_lines="21-22" %}

{: .warning }

If we get this wrong, nothing fails. The message is added to a `DbContext` that nobody saves, and it vanishes at the end of the request. Every sender in the web app has to be checked.

There are two in `QuoteController`: the `Lookup` action, and `Cover`. Swap them both, so `SaveChangesAsync` comes last.

There's a new table, so restart the AppHost. Then turn off RabbitMQ:

```powershell
$rabbit = docker ps -q --filter "name=rabbitmq"
docker stop $rabbit
```

Go to the home page and enter a registration number. It works, and we get "Finding your car". In 0203 that would have been a sad cardinal. Turn RabbitMQ on again:

```powershell
docker start $rabbit
```

It takes several seconds for everything to connect again, and then there's the car.

{: .talk }

The dispatcher checks five times a second, so every message is a little late. How could we make it quicker? What would happen if we ran two copies of the web app, with a dispatcher in each?

{: .note }

Only the web app needs an outbox, because only the web app has a database. The vehicle service doesn't save anything. If it can't publish its answer, it doesn't acknowledge the command, and RabbitMQ gives it another go.

## Step 3: Everything Else That Leaves

The outbox protects messages. But the aggregator does two other things that aren't saved in a transaction: it sends an email, and it tells the browser. In 0203 we marked a round as complete, then sent the email, and a crash between the two would lose it.

If sending an email were a message, the outbox would look after it. So let's make it one:

{% example code/src/Cardinal.Messages/SendEmail.cs %}

Something has to receive it, and it doesn't need our database. It's another small service:

```powershell
dotnet new worker -o src/Cardinal.EmailService
dotnet sln add src/Cardinal.EmailService
dotnet add src/Cardinal.EmailService package MailKit
dotnet add src/Cardinal.EmailService reference src/Cardinal.Messages src/Cardinal.Plumbing
```

Delete `Worker.cs`. The handler is `MailKitMailSender`, made asynchronous:

{% example code/src/Cardinal.EmailService/SendEmailHandler.cs %}

{% example code/src/Cardinal.EmailService/Program.cs %}

{% example code/src/Cardinal.EmailService/appsettings.json %}

{% example code/src/Cardinal.AppHost/AppHost.cs lines="38-40" mark_lines="38-40" %}

The news for the browser can be a message too. This one's an event, and the web app both publishes it and subscribes to it:

{% example code/src/Cardinal.Messages/QuoteMessages.cs lines="54-57" mark_lines="54-57" %}

{% example code/src/Cardinal.WebApp/Handlers/QuotesChangedHandler.cs %}

{% example code/src/Cardinal.WebApp/Program.cs lines="1, 25" mark_lines="1, 25" %}

That looks like a long way round. The reason for it is in the next step: we're about to wrap each handler in a transaction. If we told the browser straight away, it would ask for the list before we'd committed, and it wouldn't see the new quote.

Now the aggregator only has to know about the database and the bus:

{% example code/src/Cardinal.WebApp/Quotes/QuoteAggregator.cs lines="2-4, 10-16, 30-44, 46-61, 63-86" mark_lines="2-3, 10, 42-43, 55, 57-59, 78-85" %}

In `CompleteOverdueRoundsAsync`, `ExecuteUpdateAsync` changes the database as soon as it runs, without waiting for `SaveChangesAsync`. The transaction holds the two together.

Two controllers send emails as well. In `PaymentController`:

{% example code/src/Cardinal.WebApp/Controllers/PaymentController.cs lines="4-5, 17-22, 60-109" mark_lines="4-5, 21, 60, 101-106" %}

`db.SaveChanges()` has moved from the middle to the end, so the policy and its email are saved together. And `RetrieveController`:

{% example code/src/Cardinal.WebApp/Controllers/RetrieveController.cs lines="2-3, 12-16, 23-62" mark_lines="2-3, 15, 23, 51-56" %}

Delete the web app's `Email` folder, its `Mail` settings, its line in `Program.cs`, and the `MailKit` package:

```powershell
dotnet remove src/Cardinal.WebApp package MailKit
```

{: .talk }

In 0203, somebody could tell whether an address belonged to one of our customers by timing the Retrieve My Quotes page. Is that still true?

{: .talk }

The email service sends an email, then acknowledges the command. If it crashes in between, the customer gets two. Can we prevent that? Would it be better to send none?

## Step 4: The Inbox

We've promised that every message will be sent at least once. Now we have to cope with "more than once". An [**idempotent consumer**](https://microservices.io/patterns/communication-style/idempotent-consumer.html) can handle the same message twice, and the second time makes no difference.

Some handlers are like that already. If we save the same car twice, it's the same car. But the aggregator adds a row and counts the rows, so it isn't.

Every message has an ID. We'll write down the ones we've handled:

{% example code/src/Cardinal.WebApp/Data/ProcessedMessage.cs %}

{% example code/src/Cardinal.WebApp/Data/CardinalDbContext.cs lines="9" mark_lines="9" %}

When do we write it down? If it's before we handle the message, a crash loses it. If it's after, a crash repeats it. We've been here before, and the answer's the same: do both in one transaction.

`Cardinal.Plumbing` says what it needs:

{% example code/src/Cardinal.Plumbing/IInbox.cs %}

And the web app has the database, so that's where it goes:

{% example code/src/Cardinal.WebApp/Messaging/Inbox.cs %}

Everything the handler does with the `DbContext` is inside that transaction, including any messages it adds to the outbox. The new row, the email and the note that says "I've done this one" are all saved together, or none of them are.

In `MessageConsumer`, use the inbox if there is one:

{% example code/src/Cardinal.Plumbing/MessageConsumer.cs lines="59-62, 86-99" mark_lines="61, 86-97" %}

{% example code/src/Cardinal.WebApp/Program.cs lines="19" mark_lines="19" %}

None of our handlers have changed.

What if both copies arrive at the same moment, and neither can see the other's note? `MessageId` is the primary key, so only one of them can be saved. The other fails, and everything it did is undone. It goes back in the queue, and the next time, it's ignored.

{: .talk }

The table gets a new row for every message, for ever. When is it safe to delete one?

### Two Answers at Once

We've solved one problem, and made another. Our consumer handles up to ten messages at once, and now each handler has a transaction of its own. It [can't see what another one has done](https://www.postgresql.org/docs/current/transaction-iso.html#XACT-READ-COMMITTED) until that one commits.

Suppose we've asked three insurers and Aardvark has answered. Then Bullfrog and Capybara answer at the same moment. Each handler saves its quote and counts the answers. Each finds two: Aardvark's, and its own. So each decides that it's not the last one, and nobody finishes the round. The customer waits for the full thirty seconds, for quotes we already have.

With SQLite, this couldn't happen, because the second handler had to wait for the first one to finish. PostgreSQL lets them both carry on. That's what we wanted, but it means that when we do need to wait, we have to say so. [`FOR UPDATE`](https://www.postgresql.org/docs/current/explicit-locking.html#LOCKING-ROWS) locks a row until the end of the transaction:

{% example code/src/Cardinal.WebApp/Data/CardinalDbContext.cs lines="12-18" mark_lines="12-18" %}

{% example code/src/Cardinal.WebApp/Quotes/QuoteAggregator.cs lines="11-20" mark_lines="17-19" %}

Now the second handler waits at that line until the first has committed. Then it counts three. It only waits for answers to the *same* round. Everybody else's quotes carry on.

{: .talk }

This only went wrong if two answers arrived within a few milliseconds of each other. Would you have found it by testing? What would the customer have told you, and would you have believed them?

## Step 5: The Same News, Twice

The inbox recognises a message it's seen before. It can't recognise a *different* message that says the same thing.

Suppose Aardvark's service publishes `QuoteReceived`, then crashes before it acknowledges `QuoteRequested`. RabbitMQ delivers the request again. We ask Aardvark again, and publish another `QuoteReceived`. It's a new message with a new ID, and it's still a duplicate.

Only somebody who knows about insurance can see that. One insurer gives one answer in each round:

{% example code/src/Cardinal.WebApp/Quotes/QuoteAggregator.cs lines="11-34" mark_lines="22-28" %}

If two of them arrive at the same moment, the lock makes one of them wait, and then it finds the other. But a lock only works if everybody remembers to use it, so we'll have [the database enforce the rule](https://learn.microsoft.com/en-us/ef/core/modeling/indexes) too:

{% example code/src/Cardinal.WebApp/Data/Quote.cs lines="2, 7-8" mark_lines="2, 7" %}

If somebody ever does forget, the second quote can't be saved. The message goes back in the queue, and is ignored the next time.

### The Customer Is a Sender Too

A customer who clicks Get My Quotes twice sends us the same form twice. It's the same problem, so it has the same answer. We need an ID that's chosen *before* it's sent. That's sometimes called an [**idempotency key**](https://docs.stripe.com/api/idempotent_requests).

We already have a suitable ID. Choose the `RoundId` when we show the form, instead of when we receive it:

{% example code/src/Cardinal.WebApp/Models/CoverForm.cs lines="7-12" mark_lines="8-12" %}

{% example code/src/Cardinal.WebApp/Views/Quote/Cover.cshtml lines="9-10" mark_lines="10" %}

{% example code/src/Cardinal.WebApp/Controllers/QuoteController.cs lines="143-152, 155-212" mark_lines="147, 168-174, 180, 206-210" %}

Two clicks give us the same `RoundId`, so the second one goes straight to the quotes.

What if both arrive at exactly the same moment, and neither finds the other's round? `RoundId` is the primary key, so only one can be saved. The other gets an exception, and we know what it means.

And what about somebody who uses the Back button, changes their no-claims bonus, and tries again? The browser may show them the same form, with the same `RoundId`, but they really do want new quotes. That's why we compare the answers as well.

Restart the AppHost, because of the new index, and try double-clicking. One set of quotes, and one email.

{: .talk }

Lots of sites disable the button after the first click. Is that enough?

## Step 6: Dead Letters

In 0202 we asked what happens to a message that can never be handled. `MessageConsumer` puts it back in the queue, waits a second, and tries again, for ever. That's called a [**poison message**](https://www.rabbitmq.com/docs/quorum-queues#poison-message-handling). Ten of them would use up everything the consumer can do at once, and nothing else would be handled at all.

Try it. On RabbitMQ's management page, open the `LookupVehicle` queue, and use **Publish message** to send the word `garbage`. Then look at the vehicle service's logs. Stop the AppHost to make it end.

We need a limit, and somewhere to put the ones that reach it. RabbitMQ can do both. In `Topology`:

{% example code/src/Cardinal.Plumbing/Topology.cs mark_lines="11-12, 14-18, 23, 26-27, 31-43, 47-52, 54-55, 60-72, 74, 80-83, 92" %}

- A [**quorum queue**](https://www.rabbitmq.com/docs/quorum-queues) is RabbitMQ's more reliable kind of queue. With several RabbitMQ servers, it keeps a copy on each. We need one because it counts how many times each message has been delivered.
- [`x-delivery-limit`](https://www.rabbitmq.com/docs/quorum-queues#poison-message-handling-configuring-limit) is how many times a message can come back. The first delivery isn't counted, so 3 means four attempts.
- After that, RabbitMQ sends it to the [**dead-letter exchange**](https://www.rabbitmq.com/docs/dlx), which puts it in a queue called `DeadLetters`.

{: .note }

We [can't change a queue's arguments](https://www.rabbitmq.com/docs/queues#property-equivalence) once it exists: RabbitMQ would refuse. Ours all disappear when the AppHost stops, because we haven't given the container anywhere to keep them. On a real system, we'd need new queues and a plan for moving to them.

Now look at how we give a message back:

{% example code/src/Cardinal.Plumbing/MessageConsumer.cs lines="66-82" mark_lines="66-72, 80-82" %}

There are two changes. First, [**"nack" becomes "reject"**](https://www.rabbitmq.com/docs/quorum-queues#when-is-delivery-count-incremented). They look like the same thing, but in the version we're using, RabbitMQ 4.4, only a reject counts towards the limit. A nack means "I don't want this now", and a reject means "I tried, and it didn't work".

Second, if the message isn't valid JSON, it won't be valid next time either. `requeue: false` sends it straight to the dead letters.

Send some garbage again. This time it's in `DeadLetters`, and its headers say where it came from and why.

A dead letter isn't solved, it's only out of the way. A person has to look at it, find out what went wrong, fix it, and send the message again. So somebody needs to know when that queue isn't empty.

{: .talk }

If the database is down for ten minutes, every message fails four times in about four seconds, and ends up in `DeadLetters`. None of them are poison. How could we tell the difference?

## Step 7: The Circuit Breaker

On Aardvark's failure dashboard, `http://localhost:5238/failures`, set the delay to 100% and both times to 60000 milliseconds. Ask for some quotes.

We wait 25 seconds before we find out that Aardvark isn't answering. The next customer waits 25 seconds too, and so does the one after that. We already know what's going to happen, and we're still sending two requests for every customer to a service that's in trouble.

A [**circuit breaker**](https://learn.microsoft.com/en-us/azure/architecture/patterns/circuit-breaker) is named after the one in the fuse box:

```mermaid
flowchart LR
  Closed -- 3 failures in a row --> Open
  Open -- after 30 seconds --> HalfOpen[Half open]
  HalfOpen[Half open] -- it worked --> Closed
  HalfOpen[Half open] -- it failed --> Open
```

**Closed** means that everything's normal. After three failures in a row, it **opens**, and we stop trying: every call fails at once. After thirty seconds it's **half open**: one call goes through, to see what happens.

{% example code/src/Cardinal.Plumbing/CircuitBreaker.cs %}

There's no `HalfOpen` in the code. When the time's up, `CheckCircuit` lets one caller through, and moves `openUntil` forward so that nobody else can follow. If that call works, `Close` clears it. If it doesn't, we're already waiting again.

Lots of messages are handled at once, and they all share one breaker, so it needs a lock. It never holds the lock while it's calling somebody.

It asks a [`TimeProvider`](https://learn.microsoft.com/en-us/dotnet/standard/datetime/timeprovider-overview) what time it is, instead of using `DateTime.UtcNow`, so the tests don't have to wait thirty seconds.

Wrap it around the retries, in `QuoteRequestedHandler`:

{% example code/src/Cardinal.Insurers.Common/QuoteRequestedHandler.cs lines="6-20" mark_lines="9-10, 15-20" %}

Three failures means three customers, each with two attempts. An open circuit is just another exception, so the handler publishes `QuoteFailed`, as before.

Add it to `AddInsurer`, and all three services have one:

{% example code/src/Cardinal.Insurers.Common/InsurerExtensions.cs lines="11-19" mark_lines="15-16" %}

Its settings go in each service's `appsettings.json`. Here's Aardvark's:

{% example code/src/Cardinal.Insurers.Aardvark/appsettings.json lines="13-22" mark_lines="17-20" %}

This is a good moment to be glad that each insurer has its own program. Each has its own breaker, and Aardvark's troubles don't stop us asking Bullfrog.

Set Aardvark's delay to 0%, and its server errors to 100%. Ask for quotes four times. The first three times, it takes more than a second to find out that Aardvark isn't working. The fourth time, we know at once.

{: .note }

[Polly](https://www.pollydocs.org/) has a much better circuit breaker than this one, along with retries, timeouts and more. We wrote one to see what's inside.

{: .talk }

When the circuit is open, we tell the customer that Aardvark couldn't give them an answer. What else could we do?

## Counting the Cost

Let's count. This is everything that would be the same if we sold holidays instead of car insurance:

```powershell
Get-ChildItem src/Cardinal.Plumbing, src/Cardinal.WebApp/Messaging -Recurse -Filter *.cs |
	Where-Object FullName -NotMatch '\\(bin|obj)\\' |
	Get-Content | Where-Object { $_.Trim() } | Measure-Object
```

That's 489 lines. For comparison, the three services that know about cars and insurers have about 470 lines between them, and the web app's handlers and aggregator have about 240. So well over a third of the code that runs behind the website has nothing to do with insurance.

489 lines isn't many. But look at what kind of code it is. Nearly every line exists because of something that hardly ever happens. Most of it would look fine if it were wrong. We changed one word, "nack", and without that change, the dead letters would have looked finished and never worked.

And it isn't finished. We haven't got:

- Any way to send a dead letter back to its queue, except by hand
- Longer waits between attempts, so a ten-minute problem doesn't fill the dead letters
- Anything that follows one customer's messages from service to service
- Anything that deletes old rows from the processed messages

All of that is plumbing too. Every company that uses messages needs the same things, and that's why there are frameworks. In Chapters 4 to 6 we'll use three of them, and we'll know what they're doing for us.

{: .talk }

If this were your project, would you rather maintain this code, or depend on somebody else's? What would you want to know about theirs first?

## Tests

```powershell
dotnet test
```

The inbox and the outbox are tested together, because the promise is about both. If a handler fails, nothing's saved: not its data, not its messages, and not the note that says we've handled it.

{% example code/tests/Cardinal.Tests/Messaging/InboxTests.cs lines="39-55" %}

The web app's tests use a real PostgreSQL now, in a container, just as our RabbitMQ tests do. Starting it takes a few seconds, but all the tests share it, and each one has a database of its own. A fake database can't tell us what a real one does when two things happen at once:

{% example code/tests/Cardinal.Tests/Quotes/QuoteAggregatorTests.cs lines="30-41" %}

Take away `FOR UPDATE`, and that test fails.

The dead letters need a real RabbitMQ. This test is how we found out about "nack":

{% example code/tests/Cardinal.Tests/Plumbing/MessagingTests.cs lines="61-68" %}

The circuit breaker's tests move the clock forward themselves:

{% example code/tests/Cardinal.Tests/Plumbing/CircuitBreakerTests.cs lines="59-70" %}

And `Clicking_twice_asks_every_insurer_twice` has a new name:

{% example code/tests/Cardinal.Tests/Http/JourneyTests.cs lines="185-193" %}

## Exercise: A Breaker for the Vehicle Service

When the Vehicle Information Service is down, every customer waits for three attempts before we tell them. Add a circuit breaker to `Cardinal.VehicleService`. This isn't in the completed code.

### Hints

- `QuoteRequestedHandler` shows how to use it. The rest is two lines in `Program.cs`, and some settings.
- There are three copies of the vehicle service, and each has its own breaker. How many failures will it take before all three are open? How could they share one?
- "That's not a valid registration number" must not count as a failure. Does it? Why not?
- When the circuit's open, the customer gets "We can't find your car at the moment" straight away, with a Try Again button. If they click it at once, what happens? Is that what you'd want?
- For a bigger challenge: a car isn't like a quote. There's no deadline, and nobody else to ask. Instead of failing, could the service leave its messages in the queue until the circuit closes?

## Next

We can lose any program at any moment, and Cardinal carries on. There's one part we haven't touched, and it's the part with the money in it. In the next episode, a customer pays for a policy, and then the insurer won't give it to them.
