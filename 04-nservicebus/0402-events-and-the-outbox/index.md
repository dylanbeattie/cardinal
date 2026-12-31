---
title: "0402: Events and the Outbox"
summary: "Looking up a car moves to NServiceBus, with its events, its last try, and its outbox."
nav_order: 402
parent: "Chapter 4: NServiceBus"
has_children: true
body_class: draft
---

# 0402: Events and the Outbox

Looking up a car moves to NServiceBus, with its events, its last try, and its outbox.

## What We'll Cover

- Sharing the setup between endpoints, and choosing how many times to try
- Publishing and subscribing to events
- The last try: how the customer finds out when something fails
- The built-in outbox, and idempotency
- The transactional session: saving and sending from a controller
- Keeping a customer's request in one trace

## The Problem

In 0401, we moved a message that nobody answers. Most of our messages aren't like that. When a customer types in their registration number, this happens:

```mermaid
sequenceDiagram
	participant W as Web app
	participant V as Vehicle service
	participant P as Valuation service
	W->>V: LookupVehicle
	V->>W: VehicleFound
	V->>P: VehicleFound
	P->>W: VehicleValued
```

`VehicleFound` goes to two services, so we'll move all of this together. That gives us two new problems. The web app has to *receive* messages from NServiceBus, and save what's in them. And it has to send one from a controller, without going through our own outbox.

{: .note }

Particular Software sponsors this series. There's more about what that means at the start of [0401](../0401-a-first-nservicebus-endpoint/).

Everything in `src` builds after every step here, but we can't look up a car again until the end of Step 4.

## Step 1: One Way to Set Up an Endpoint

In 0401, we set up two endpoints, and wrote nearly the same code in both. We're about to add two more. It's time to write it once.

There's something to add to it, too. NServiceBus tries a message 24 times by default, and takes more than a minute over it. That was fine for an email. But now there's a customer who's looking at the page and waiting for their car, and a minute is far too long.

We'll go back to what `Retry` did: three tries, with a gap of one second and then two. If we still can't find the car after that, somebody has to tell the customer. So the endpoint needs to know how many times it's going to try, and so does a handler that has bad news. That number goes in a class of its own:

{% example code/src/Cardinal.Plumbing/RetryExtensions.cs %}

Then the endpoint:

{% example code/src/Cardinal.Plumbing/EndpointExtensions.cs exclude_lines="38" %}

- [**Immediate retries**](https://docs.particular.net/nservicebus/recoverability/configure-immediate-retries) happen one straight after another. If a service is down, it's probably still down a millisecond later, so we don't want any.
- [**Delayed retries**](https://docs.particular.net/nservicebus/recoverability/configure-delayed-retries) wait first. We want two, and each wait is a second longer than the one before.
- `error` is the default, but now we can see it.
- `customise` is for anything that only one endpoint needs. The web app will use it in Step 3.

Now the email service's `Program.cs` is short again:

{% example code/src/Cardinal.EmailService/Program.cs mark_lines="5" %}

Emails get three tries now as well. We'll come back to whether that's enough in 0406.

NServiceBus doesn't tell a handler which try is its last. But it does count them, in one of the message's [headers](https://docs.particular.net/nservicebus/messaging/headers), and that's what `IsLastTry` looks at.

## Step 2: The Vehicle and Valuation Services

This is the whole of the vehicle service's `Program.cs`:

{% example code/src/Cardinal.VehicleService/Program.cs mark_lines="11-14" %}

And this is its handler:

{% example code/src/Cardinal.VehicleService/LookupVehicleHandler.cs lines="8-24, 43-44" mark_lines="11-12, 15-17, 22, 43" %}

`context` is how a handler does anything with messages: it can `Send` or `Publish`. The call to `Retry` has gone. If the Vehicle Information Service is down, `ActuallyLookupVehicleAsync` throws an exception. We don't catch it, so NServiceBus does, and gives us the message again a second later.

The third time, we do catch it. NServiceBus won't try again after that, and somebody's waiting for an answer, so we publish `VehicleLookupFailed`, as we did before.

Once we've published that, we've dealt with the message, so it doesn't go to the error queue. That's how 0301 worked too.

{: .talk }

We could leave the `catch` out. The message would go to the error queue, where somebody could look at it and try it again. But who would tell the customer? In 0405, we'll do it that way, and find another way to tell them.

`Retry` had another job: it gave up on a slow request. NServiceBus doesn't do that. `HttpClient` gives up by itself, but [not for 100 seconds](https://learn.microsoft.com/en-us/dotnet/api/system.net.http.httpclient.timeout), so we've changed that to 4. `Retry` also waited longer each time. Now every try gets the same 4 seconds.

The valuation service changes in the same way:

{% example code/src/Cardinal.ValuationService/VehicleFoundHandler.cs lines="7-22" mark_lines="10, 13, 16-18, 21" %}

It never says that it wants to hear about `VehicleFound`. It has a handler for it, and that's enough. NServiceBus [subscribes](https://docs.particular.net/nservicebus/messaging/publish-subscribe/) when the program starts.

Delete the settings for `Retry` from both services' `appsettings.json`.

## Step 3: Receiving Messages in the Web App

When `VehicleFound` arrives, the web app saves the car. In 0204, we built an inbox and an outbox to make sure that everything a handler does happens once, or not at all. NServiceBus has its own, and it needs somewhere to keep it:

```powershell
dotnet add src/Cardinal.WebApp package NServiceBus.Persistence.Sql
dotnet add src/Cardinal.WebApp package NServiceBus.Persistence.Sql.TransactionalSession
```

{% example code/src/Cardinal.WebApp/Messaging/DatabaseExtensions.cs %}

NServiceBus keeps its [outbox](https://docs.particular.net/nservicebus/outbox/) in our database, in the same transaction as our own changes. That's the same idea as ours, so it has the same requirement: it has to be able to use our database. It doesn't support SQLite, but it does [support PostgreSQL](https://docs.particular.net/persistence/sql/dialect-postgresql), and we've been using that since 0204.

`UseDatabase` turns on the outbox. When a handler runs, NServiceBus opens a connection and starts a transaction. Anything we send is saved in that transaction, and only goes to RabbitMQ once it's been committed. NServiceBus also saves the ID of the message we're handling, so if it turns up again, it's ignored. That's our outbox and our inbox, in one line.

But it only works if our changes are in the same transaction. That's what `AddDatabase` is for. Inside one of NServiceBus's handlers, it gives us a `CardinalDbContext` that uses NServiceBus's connection. Anywhere else, including in our own handlers, it gives us an ordinary one.

So now we've got two outboxes in one database. They don't know about each other, and they don't need to. A message goes through one of them or the other, never both.

The web app isn't a send-only endpoint any more. In `Program.cs`, replace `AddDbContext`, and everything we wrote to set up the endpoint in 0401:

{% example code/src/Cardinal.WebApp/Program.cs lines="32-57" mark_lines="45-57" %}

The other endpoints don't need an outbox. What they do is safe to do twice, and they don't have a database.

`VehicleHandler` hardly changes at all. It has a new interface, and a `context`:

{% example code/src/Cardinal.WebApp/Handlers/VehicleHandler.cs lines="7-38" mark_lines="8-10, 12, 24, 26, 30, 33, 37" %}

`ValuationHandler` is the same. NServiceBus finds them both, so delete `VehicleHandlerExtensions` and `ValuationHandlerExtensions`, and the two lines in `Program.cs` that call them.

## Step 4: Sending Messages From a Controller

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

{% example code/src/Cardinal.WebApp/Controllers/QuoteController.cs lines="13-19, 51-75" mark_lines="17, 54-64, 70, 72-73" %}

We open the session before we look for the request, because we can't change a connection once we've started using it. If we return early, we never commit, and that's fine: there's nothing to save.

`QuoteController` has a `bus` as well as a `session`. `Cover` still asks for quotes through our own outbox, and that's for the next episode.

We've written the same code twice. It's tempting to tidy it up, but we'll leave it for now.

## Running It

Run it, look up a car, get some quotes, and buy a policy. It should look just as it did before, apart from that second.

On RabbitMQ's management page, `Cardinal.VehicleService`, `Cardinal.ValuationService` and `Cardinal.WebApp` each have a queue. The ones for `LookupVehicle`, `VehicleFound` and the rest have gone. The ones for quotes and purchases are still ours.

### Break It

Go to the Vehicle Information Service's failure dashboard, at `http://localhost:5236/failures`, set server errors to 100%, and look up a car.

- On the Aspire dashboard, `vehicle-service` logs that it's going to try again in one second, then two.
- After about five seconds, the page says that we can't find the car at the moment, and offers to try again.
- There's nothing in the error queue, because we've dealt with it.

Set it back to 0%, and click **Try Again**.

### Watch It

By default, everybody who receives an **event** starts a new trace, with a link to the old one. That makes sense if one event sets off thousands of things. For us, it cuts a customer's request into pieces: the lookup is in one trace, and saving the car is in another. NServiceBus runs every message through a [pipeline](https://docs.particular.net/nservicebus/pipeline/), and we can [add a step of our own](https://docs.particular.net/nservicebus/pipeline/manipulate-with-behaviors):

{% example code/src/Cardinal.Plumbing/SameTraceBehavior.cs %}

Then register it in `EndpointExtensions`, after the retries:

{% example code/src/Cardinal.Plumbing/EndpointExtensions.cs lines="33-41" %}

{: .note }

Our own metrics only count the messages that go through our own plumbing. So the charts in Grafana for handling times and retries will get emptier with each episode, until we change them in 0404.

## Where We've Got To

| Conversation | Runs on |
|---|---|
| Emails | NServiceBus |
| Cars | NServiceBus |
| Quotes | Our plumbing |
| Purchases | Our plumbing |

| Lines of C# in `src` | 0301 | 0401 | 0402 |
|---|---|---|---|
| `Cardinal.Plumbing` | 612 | 607 | 680 |
| `Cardinal.WebApp` | 1,629 | 1,669 | 1,713 |
| Everything | 3,244 | 3,283 | 3,377 |

It's still going up. The two services got shorter, but connecting the web app's database to NServiceBus took more than we saved. We only have to do that once.

{: .talk }

If you had to stop here, would you keep what we've done so far, or go back? What would the next person to work on this need to know?

## Tests

```powershell
dotnet test
```

[`NServiceBus.Testing`](https://docs.particular.net/nservicebus/testing/) has a fake `context` that remembers what a handler did with it. There's no RabbitMQ, and nothing to set up:

{% example code/tests/Cardinal.Tests/Services/LookupVehicleHandlerTests.cs lines="28-43" %}

`IsLastTry` in that test puts a header on the message, as NServiceBus would.

We also have to test that we've plugged everything in properly. These use a real PostgreSQL and a real RabbitMQ, and the last one checks that `IsLastTry` is right about which try is the last:

{% example code/tests/Cardinal.Tests/Messaging/EndpointTests.cs lines="43-81" %}

## Next

[0403: Scatter-Gather with NServiceBus](../0403-scatter-gather-with-nservicebus/). We ask three insurers for a quote, and collect the answers. We'll need that session again, and we'll need to know when to stop waiting.
