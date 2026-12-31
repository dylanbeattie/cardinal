---
title: "0401: A First NServiceBus Endpoint"
summary: "We move one message to NServiceBus, and leave everything else running on our own plumbing."
nav_order: 401
parent: "Chapter 4: NServiceBus"
has_children: true
body_class: draft
---

# 0401: A First NServiceBus Endpoint

We move one message to NServiceBus, and leave everything else running on our own plumbing.

{: .important }

Particular Software, who make NServiceBus, paid for this series to be made. That's sponsorship, not editorial control. They can correct facts, but not opinions. This isn't an advertisement: we'll show what NServiceBus costs us, as well as what it saves. The next two chapters do the same job with MassTransit and Brighter, so that you can compare them and decide for yourself.

## What We'll Cover

- Replacing a messaging system one conversation at a time
- Endpoints, commands and handlers
- Routing, and send-only endpoints
- Recoverability: retries, and the error queue
- A bridge between our outbox and NServiceBus

## The Problem

Cardinal works. It retries, it survives a crash, it never sends an email about nothing, and we can follow a request through all of it. But look at what we had to write:

| In `Cardinal.Plumbing` | What it does |
|---|---|
| `RabbitMqConnection`, `RabbitMqMessageBus`, `Topology` | Talks to RabbitMQ |
| `MessageEnvelope`, `MessageConsumer`, `IMessageHandler` | Turns bytes into method calls |
| `Retry`, `CircuitBreaker` | Tries again, or doesn't |
| `IInbox`, and an outbox in the web app | Makes sure things happen once |
| `MessageTracing`, `PlumbingMetrics` | Tells us what's going on |

That's 612 lines of C#, and not one of them is about car insurance. We also have to look after them. When RabbitMQ changes, or somebody finds a bug, that's our problem.

[NServiceBus](https://docs.particular.net/nservicebus/) does nearly all of those jobs. It's a library, not a server: RabbitMQ is still there, and our messages still go through it.

### One Conversation at a Time

We could replace all of our plumbing at once. It wouldn't build until we'd changed every service, and if something didn't work, it could be anywhere. In a real system, with real customers, nobody would let us.

So we'll move a piece at a time, and Cardinal will work after each one. That's sometimes called the [strangler fig](https://martinfowler.com/bliki/StranglerFigApplication.html) pattern: the new system grows around the old one, until there's nothing left of it.

What's a piece? The obvious answer is a service. But the vehicle service publishes `VehicleFound`, and both the web app and the valuation service want it. If we only moved the vehicle service, it would have to publish everything twice. It's easier to move a **conversation**: a question, its answers, and everybody who's listening.

```mermaid
flowchart LR
	A["0401<br>Emails"] --- B["0402<br>Cars"] --- C["0403<br>Quotes"] --- D["0404<br>Purchases"]
```

Emails are the shortest conversation we have. There's one message, `SendEmail`, one service that handles it, and no answer.

## Step 1: The Messages

`Cardinal.Messages` needs one small package, with nothing in it but interfaces. `Cardinal.Plumbing` needs NServiceBus itself, and the package that connects it to RabbitMQ:

```powershell
dotnet add src/Cardinal.Messages package NServiceBus.MessageInterfaces
dotnet add src/Cardinal.Plumbing package NServiceBus
dotnet add src/Cardinal.Plumbing package NServiceBus.RabbitMQ
```

Don't remove `RabbitMQ.Client`. Our own plumbing still uses it.

We wrote our own `ICommand` and `IEvent` in 0202. NServiceBus has [the same two](https://docs.particular.net/nservicebus/messaging/messages-events-commands), with the same meanings, so delete ours. Then each file of messages needs `using NServiceBus;`:

{% example code/src/Cardinal.Messages/SendEmail.cs mark_lines="1-2" %}

Our message bus doesn't mind whose interfaces they are. It carries on working, with NServiceBus's:

{% example code/src/Cardinal.Plumbing/IMessageBus.cs %}

`Cardinal.Plumbing` only knew about `Cardinal.Messages` because of those two interfaces. Now we can remove that project reference, and the `using` directives that went with it.

Build it, and run it. Nothing's different yet, and that's what we want.

## Step 2: An Endpoint

In NServiceBus, each service is an [**endpoint**](https://docs.particular.net/nservicebus/endpoints/). It has a name, and one queue, with the same name. This is the whole of the email service's `Program.cs`:

{% example code/src/Cardinal.EmailService/Program.cs mark_lines="6-15" %}

That's the least we can get away with:

- The [**transport**](https://docs.particular.net/transports/) is RabbitMQ. It could be Azure Service Bus, Amazon SQS or SQL Server, and our handlers wouldn't change.
- The [**serialiser**](https://docs.particular.net/nservicebus/serialization/) turns our messages into JSON. There isn't a default, so we have to choose one.
- [`EnableInstallers`](https://docs.particular.net/nservicebus/operations/installers) creates the queues and exchanges when the program starts. That was our `Topology`.

NServiceBus also [checks that RabbitMQ is set up properly](https://docs.particular.net/transports/rabbitmq/connection-settings#delivery-limit-validation), by asking its management API. That's what `ManagementApiConfiguration` is for. Aspire puts the API on a random port, so the AppHost has to pass it on:

{% example code/src/Cardinal.AppHost/AppHost.cs lines="44-60" mark_lines="52" %}

We haven't said what to do when something goes wrong, but NServiceBus has an answer for that already. It's called [**recoverability**](https://docs.particular.net/nservicebus/recoverability/), and it does the same job as `Retry`, from 0202. By default, it tries a message six times, one straight after another. Then it waits for 10 seconds and does that again, then for 20, then for 30. That's 24 tries. If they all fail, the message goes to a queue called [`error`](https://docs.particular.net/nservicebus/recoverability/configure-error-handling). That's our dead letter queue, except that there's one for the whole system.

That's a lot more patient than `Retry` was, and it's fine for an email, because nobody's looking at a web page and waiting for it.

NServiceBus finds our [message handlers](https://docs.particular.net/nservicebus/handlers/) by itself, so there's no list of them. This is the only one:

{% example code/src/Cardinal.EmailService/SendEmailHandler.cs mark_lines="9-11" %}

It has a new interface, and a `context` instead of a cancellation token. We'll do more with `context` in the next episode. Everything that's about email is the same.

{: .talk }

In our version, every kind of message had a queue of its own. In NServiceBus, every kind of message that a service handles shares one. What happens to the quick messages if somebody sends ten thousand slow ones? When would you split a service into two endpoints?

## Step 3: A Bridge

The email service is listening to NServiceBus now, but nobody's talking to it. The web app still sends `SendEmail` to our own queue, and there's nobody at the other end.

The web app sends that message from three places: `QuoteAggregator`, `PurchaseSaga` and `RetrieveController`. We don't want to change any of them yet. They all save their messages in our outbox, and one class takes them out again. If we change that class, nobody else has to know.

First, the web app has to be an endpoint. It only sends messages with NServiceBus, and doesn't receive any, so it can be a [**send-only**](https://docs.particular.net/nservicebus/endpoints/#send-only) endpoint. That doesn't have a queue of its own:

{% example code/src/Cardinal.WebApp/Program.cs lines="32-36, 54-65" mark_lines="33, 54-65" %}

Most of that is the same as the email service. It doesn't need `EnableInstallers`, because it has no queue to create.

A command goes to one place, and in NServiceBus, [the sender has to say where](https://docs.particular.net/nservicebus/messaging/routing). In our version, the queue had the same name as the message, so there was nothing to say.

Then the bridge, which takes an email from our outbox and gives it to NServiceBus:

{% example code/src/Cardinal.WebApp/Messaging/NServiceBusBridge.cs %}

[`IMessageSession`](https://docs.particular.net/nservicebus/messaging/send-a-message) is how to send a message when we aren't handling one. There are two details here that are easy to miss:

- **The ID.** If the web app crashes after sending an email, and before deleting it from the outbox, it sends it again. With the same [message ID](https://docs.particular.net/nservicebus/messaging/message-identity), somebody could tell that it's the same one.
- **The trace.** The dispatcher runs on a timer, so it isn't part of anybody's request. The outbox remembers which trace each message belongs to, and we go back to that before we send it.

`OutboxDispatcher` has to choose:

{% example code/src/Cardinal.WebApp/Messaging/OutboxDispatcher.cs lines="39-57" mark_lines="40-45, 47-51" %}

That's the only place in Cardinal that knows we've got two messaging systems. We'll delete it when we've only got one.

{: .talk }

We changed the sender and the receiver together, and Aspire starts with an empty RabbitMQ every time. A real one wouldn't be empty. What happens to the emails that are in our old `SendEmail` queue when we switch? Which would you deploy first, the web app or the email service?

## Running It

Get some quotes, and look in Mailpit. The email's there, as before.

Open RabbitMQ's management page. Most of the queues are ours. There's a new one called `Cardinal.EmailService`, and one called `error`. There are 28 more with names like `nsb.v2.delay-level-05`. RabbitMQ can't deliver a message later by itself, so NServiceBus [built something that can](https://docs.particular.net/transports/rabbitmq/delayed-delivery): a message that's due in 30 seconds passes through a few of those on its way.

{: .note }

NServiceBus is a commercial product, and it's free for development. Once the trial has ended, each program logs an error about a licence when it starts, but everything still works. There's more about this in [0404](../0404-deleting-the-plumbing/).

### Break It

Tell the email service to look for the mail server in the wrong place. While everything's running, change `Mail:Port` to 1026 in its `appsettings.json`, and get some quotes. We don't have to restart it: .NET notices that the file's changed, and the handler reads the port for every email.

{: .note }

It's simpler to stop `mailpit` in the Aspire dashboard, but that doesn't do what we want. Aspire's proxy still accepts the connection, and nobody answers, so the email waits instead of failing.


- The quotes page works. Nobody's waiting for the email.
- On the Aspire dashboard, `email-service` logs an exception, and says that it's going to try again. It does that over and over.

Now change the port back to 1025. The email arrives, although we didn't send it again. It was in RabbitMQ all along, and NServiceBus was still trying.

Then break it again, get some more quotes, and leave it alone this time. After two or three minutes, NServiceBus gives up, and there's a message in `error`. Look at its headers in RabbitMQ. NServiceBus has added the exception, the stack trace, and the name of the queue that it came from. Our dead letters didn't have the exception in them. To find out what went wrong, we had to look in the logs.

Change the port back to 1025 when you've finished.

{: .talk }

The email's still in the error queue, and it would work if we tried it again. How would you do that? How would you do it for a thousand of them? We'll come back to this in 0406.

### Watch It

NServiceBus [creates its own spans](https://docs.particular.net/nservicebus/operations/opentelemetry), and passes the trace on in its own headers. We only have to listen:

{% example code/src/Cardinal.Plumbing/TelemetryExtensions.cs lines="14-25" mark_lines="17, 20" %}

Find a request for quotes in the Aspire dashboard. The email is still part of the same trace, although it went through a different messaging system from everything before it.

## Where We've Got To

| Conversation | Runs on |
|---|---|
| Emails | NServiceBus |
| Cars | Our plumbing |
| Quotes | Our plumbing |
| Purchases | Our plumbing |

Here's every line of C# in `src`, including the blank ones:

| | 0301 | 0401 |
|---|---|---|
| `Cardinal.Plumbing` | 612 | 607 |
| `Cardinal.WebApp` | 1,629 | 1,669 |
| Everything | 3,244 | 3,283 |

We've written more code than we've deleted. For as long as we have two messaging systems, we have to look after both. That's the price of doing it safely, and it's why it matters that we finish.

{: .talk }

Plenty of teams stop half way. The first few services move, something more urgent turns up, and five years later there are still two of everything. How would you stop that from happening?

## Tests

```powershell
dotnet test
```

The bridge is the new part, so that's what we test. This one uses a real PostgreSQL and a real RabbitMQ, and checks the ID and the trace as well as the email:

{% example code/tests/Cardinal.Tests/Messaging/EndpointTests.cs lines="19-37" %}

## Next

[0402: Events and the Outbox](../0402-events-and-the-outbox/). An email is one message, and nobody answers it. Next we'll look up the customer's car, where there's a reply, and more than one service that wants to hear it.
