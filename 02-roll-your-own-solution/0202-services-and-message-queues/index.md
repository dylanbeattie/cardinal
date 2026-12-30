---
title: "0202: Services and Message Queues"
summary: "We split Cardinal into services, run them with Aspire, and connect them with RabbitMQ using the raw .NET client."
nav_order: 202
parent: "Chapter 2: Roll Your Own"
has_children: true
body_class: draft
---

# 0202: Services and Message Queues

We split Cardinal into services, run them with Aspire, and connect them with RabbitMQ using the raw .NET client.

## What We'll Cover

- Why move work out of the web app into separate services
- Aspire: running the web app, services, RabbitMQ and the simulated services together
- RabbitMQ basics: connections, channels, exchanges, queues and bindings
- Commands and events: telling something to happen vs saying something happened
- Competing consumers: scaling out by running more than one copy
- Message contracts, serialisation and versioning

## The Problem

In [0201]({{ '/02-roll-your-own-solution/0201-background-work-and-retries/' | relative_url }}), we moved the vehicle lookup out of the request. Then we restarted the server, and the customer waited forever. The database said we were looking for their car. The message that told us to look was in memory, and it was gone.

We need a queue that isn't part of our application. That's what a [**message broker**](https://www.rabbitmq.com/tutorials/amqp-concepts) is: a separate program that looks after messages until somebody has dealt with them. We'll use [RabbitMQ](https://www.rabbitmq.com/).

Once the queue is somewhere else, the code that reads from it can be somewhere else too. The vehicle lookup doesn't need web pages or a database, so it'll become a small program of its own. We can restart the website without interrupting a lookup, and restart the lookups without taking down the website.

{: .talk }

We're about to turn one program into several. What gets harder? Think about running it on your own computer, finding out why something failed, and deploying a change that affects two of them.

## Step 1: Run Everything at Once

We already have eight programs to start: Cardinal, six external services and a mail server. We're about to add three more, so first we need a better way to run them.

[Aspire](https://aspire.dev/) lets us describe a whole system in C#. We write a project called an [**AppHost**](https://aspire.dev/get-started/app-host/), which lists everything we need, and running it starts the lot. Create one, and add it to the solution:

```powershell
dotnet new install Aspire.ProjectTemplates
dotnet new aspire-apphost -o src/Cardinal.AppHost
dotnet sln add src/Cardinal.AppHost
```

At the time of writing, Aspire brings in a version of `YamlDotNet` with a known vulnerability, and we get a warning every time we build. Ask for a newer version ourselves, and we'll get that one instead:

```powershell
dotnet add src/Cardinal.AppHost package YamlDotNet
```

Change the target framework to `net11.0`, to match everything else:

{% example code/src/Cardinal.AppHost/Cardinal.AppHost.csproj exclude_lines="13" %}

Aspire will run the external services from the same container images that Docker Compose has been using. Stop the old ones, and make sure the images are up to date. In `external-services/code`:

```powershell
docker compose down
docker compose build
```

Then describe the system, in `AppHost.cs`:

{% example code/src/Cardinal.AppHost/AppHost.cs exclude_lines="16-34" %}

And the web app, just before `builder.Build()`:

```csharp
builder.AddDotnetProject(
	"webapp",
	"../Cardinal.WebApp",
	options => options.LaunchProfileName = "http"
);
```

Three things to notice:

- Every external service keeps the port it had before, so none of Cardinal's settings change. Each gets a link to its failure dashboard.
- Mailpit moves here from `compose.yaml`. From now on, one command starts everything.
- Our [launch settings](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/environments) have an `http` and an `https` profile. We ask for `http`, so there's one address to remember: `http://localhost:5042`.

Run it:

```powershell
dotnet run --project src/Cardinal.AppHost
```

The console shows a link to the [Aspire dashboard](https://aspire.dev/dashboard/overview/). That's a list of everything that's running, with its logs, its links, and buttons to stop and start it. Get a quote, and check that everything works as it did before.

{: .note }

Aspire is a tool for development. It isn't a broker or a framework, and nothing in the web app knows it's there. Stop the AppHost and we can still run the web app on its own.

## Step 2: A Database That Survives

In 0201 we used a database file to show what a restart does. We'll keep it. In `appsettings.json`:

{% example code/src/Cardinal.WebApp/appsettings.json lines="9-11" mark_lines="10" %}

In `Program.cs`, delete the two lines that held a connection open, and their comment. They kept the in-memory database alive, and a file doesn't need that. Delete `using Microsoft.Data.Sqlite;` too. Here's what's left:

{% example code/src/Cardinal.WebApp/Program.cs lines="26-30" %}

And keep the database out of Git, in the web app's `.gitignore`:

```text
# The database. Delete it to start again.
cardinal.db*
```

{: .warning }

[`EnsureCreated`](https://learn.microsoft.com/en-us/ef/core/managing-schemas/ensure-created) creates the database if it isn't there, but never changes one that is. We'll be adding columns, in this episode and the next. Whenever `QuoteRequest` changes, stop Cardinal and delete `cardinal.db` from `src/Cardinal.WebApp`. A real system would use [migrations](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/).

## Step 3: Meet RabbitMQ

Add the package that lets [Aspire run RabbitMQ](https://aspire.dev/integrations/messaging/rabbitmq/rabbitmq-get-started/):

```powershell
dotnet add src/Cardinal.AppHost package Aspire.Hosting.RabbitMQ
```

In `AppHost.cs`, add RabbitMQ, and tell the web app about it:

{% example code/src/Cardinal.AppHost/AppHost.cs lines="16-24" mark_lines="16, 23-24" %}

[`WithReference`](https://aspire.dev/get-started/app-host/#dissecting-the-apphost-code) gives the web app a connection string called `rabbitmq`, with the address and password that Aspire chose. `WaitFor` doesn't start the web app until RabbitMQ is ready.

Run it again. In the Aspire dashboard, open RabbitMQ's [management page](https://www.rabbitmq.com/docs/management). The user name and password are in the resource's details, as environment variables. There's nothing much to see yet, but these are the words we need:

- A [**connection**](https://www.rabbitmq.com/docs/connections) is a network connection from one of our programs to RabbitMQ. They're slow to open, so each program has one and keeps it.
- A [**channel**](https://www.rabbitmq.com/docs/channels) is a lightweight conversation inside a connection. We can have lots, and they're cheap.
- A [**queue**](https://www.rabbitmq.com/docs/queues) holds messages until somebody has dealt with them.
- An [**exchange**](https://www.rabbitmq.com/docs/exchanges) is where messages arrive. It doesn't keep them: it decides which queues get a copy.
- A [**binding**](https://www.rabbitmq.com/docs/exchanges#what-are-bindings) connects a queue to an exchange.

```mermaid
flowchart LR
  S[Sender] --> E[Exchange]
  E -- binding --> Q1[Queue] --> R1[Receiver]
  E -- binding --> Q2[Queue] --> R2[Receiver]
```

We always send to an exchange, never straight to a queue. The sender doesn't know which queues there are, or whether there are any.

## Step 4: Agree What to Say

Two programs that talk to each other have to agree on what the messages look like. Ours are both written in C#, so they can share a small project that holds nothing else:

```powershell
dotnet new classlib -o src/Cardinal.Messages
dotnet sln add src/Cardinal.Messages
```

Delete `Class1.cs`. There are two kinds of message, and the difference matters more than it looks:

{% example code/src/Cardinal.Messages/ICommand.cs %}

{% example code/src/Cardinal.Messages/IEvent.cs %}

The interfaces are empty. They're labels, so that the compiler can stop us mixing up the two.

A [**command**](https://www.enterpriseintegrationpatterns.com/patterns/messaging/CommandMessage.html) is an instruction. `LookupVehicle` means "please look this up", and exactly one service should do it. An [**event**](https://www.enterpriseintegrationpatterns.com/patterns/messaging/EventMessage.html) is news. `VehicleFound` means "this happened", and whoever sent it doesn't know who's listening.

{% example code/src/Cardinal.Messages/VehicleMessages.cs %}

`FuelType` is part of a message now, so `FuelType.cs` moves from the web app's `Data` folder to `Cardinal.Messages`, and its namespace changes to match. `QuoteRequest` needs `using Cardinal.Messages;`.

One command, and three ways it can turn out. Look at what's in them:

- `LookupVehicle` has the registration number as well as the ID. The channel's message only had an ID, because the worker could look up the rest. The vehicle service won't have a database, so the message has to contain everything it needs.
- `VehicleFound` uses our words, not the Vehicle Information Service's. Theirs has a `primaryColour` and a `manufactureDate`, and its own names for fuels. If we change supplier, only one service has to know.

{: .talk }

Should the vehicle service read the quote request from our database, instead of getting everything in a message? It would be less code. What would happen when we wanted to rename a column?

## Step 5: Send a Message

Sending and receiving messages has nothing to do with insurance, and every one of our services needs it. It goes in a project of its own, which we'll call `Cardinal.Plumbing`:

```powershell
dotnet new classlib -o src/Cardinal.Plumbing
dotnet sln add src/Cardinal.Plumbing
dotnet add src/Cardinal.Plumbing package RabbitMQ.Client
dotnet add src/Cardinal.Plumbing package Microsoft.Extensions.Hosting
dotnet add src/Cardinal.Plumbing reference src/Cardinal.Messages
```

Delete `Class1.cs` again. First, the connection:

{% example code/src/Cardinal.Plumbing/RabbitMqConnection.cs %}

It's [`Lazy`](https://learn.microsoft.com/en-us/dotnet/framework/performance/lazy-initialization), so it opens once, when it's first needed, even if ten threads ask for it at the same moment.

Next, the queues and exchanges. They don't exist until somebody creates them, which RabbitMQ calls [**declaring**](https://www.rabbitmq.com/tutorials/amqp-concepts#queues) them:

{% example code/src/Cardinal.Plumbing/Topology.cs %}

This is the most important file in the project, because it's where commands and events become different things:

```mermaid
flowchart LR
  W[Web app] -- send --> C[LookupVehicle queue] --> V[Vehicle service]
  V -- publish --> X[VehicleFound exchange]
  X --> Q1[Web app's queue] --> W2[Web app]
  X --> Q2[Valuation service's queue] --> VS[Valuation service]
```

A command has one queue. An event has an exchange, and each subscriber brings a queue of its own. [`Fanout`](https://www.rabbitmq.com/docs/exchanges#fanout) means "give a copy to every queue that's bound to you".

[`durable: true`](https://www.rabbitmq.com/docs/queues#durability) means the queue is still there after RabbitMQ restarts.

{: .note }

Sender and receiver both declare the command's queue. If only the receiver did, and we sent a message before the receiver had ever run, RabbitMQ would have nowhere to put it. It would throw the message away without telling us. Events are different: if nobody has ever subscribed, there's nobody to miss it.

Now, what we want the rest of our code to see:

{% example code/src/Cardinal.Plumbing/IMessageBus.cs %}

And how it works:

{% example code/src/Cardinal.Plumbing/RabbitMqMessageBus.cs %}

- RabbitMQ carries bytes, and doesn't care what they mean. Ours are JSON, so we can read them on the management page, and so could a service that isn't written in .NET.
- [`Persistent`](https://www.rabbitmq.com/docs/publishers#message-properties) asks RabbitMQ to write the message to disk.
- [**Publisher confirms**](https://www.rabbitmq.com/docs/confirms#publisher-confirms) make `BasicPublishAsync` wait until RabbitMQ says it has the message. Without them, we'd carry on as soon as the bytes had left our program, whether or not they arrived.
- Every message has an ID. Nothing uses it yet. In 0204 it'll turn out to be very useful.

Finally, a method to register it all:

```csharp
using Microsoft.Extensions.DependencyInjection;

namespace Cardinal.Plumbing;

public static class PlumbingExtensions {
	extension(IServiceCollection services) {
		public IServiceCollection AddMessaging()
			=> services
				.AddSingleton<RabbitMqConnection>()
				.AddSingleton<IMessageBus, RabbitMqMessageBus>();
	}
}
```

The [`extension` block](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/keywords/extension) says which type we're extending. Everything inside it is an extension method, so we don't have to repeat `this IServiceCollection services` for each one.

{: .talk }

We open a channel for every message, and declare the queue every time. That's a few extra trips to RabbitMQ for each message. When would that matter? What would we have to be careful about if we kept one channel, and shared it between threads?

## Step 6: Receive a Message

We'd like to write a class that deals with one message, and not think about queues at all:

{% example code/src/Cardinal.Plumbing/IMessageHandler.cs %}

Something has to sit between RabbitMQ and that class. Here it is:

{% example code/src/Cardinal.Plumbing/MessageConsumer.cs %}

There's a lot here, so take it from the top.

**`ExecuteAsync`** opens a channel, declares the queue, and starts consuming. It looks for `IEvent` to decide which kind of queue it needs. A subscriber's queue is named after the application, so the web app's is `Cardinal.WebApp.VehicleFound`.

[**Prefetch**](https://www.rabbitmq.com/docs/consumer-prefetch) is how many messages RabbitMQ will give us before we've finished any. Without a limit, it would give one program the whole queue. Ten is a guess: enough that one slow message doesn't hold up all the others, but not so many that we swamp a service that's already struggling.

**`ReceiveAsync`** turns the bytes back into a message, creates a scope, and calls the handler. Then it sends an [**acknowledgement**](https://www.rabbitmq.com/docs/confirms#consumer-acknowledgements). This is what we've been missing. RabbitMQ keeps the message until we say we've finished with it. If our program crashes or loses its connection first, RabbitMQ gives the message to somebody else.

[`autoAck: false`](https://www.rabbitmq.com/docs/confirms#acknowledgement-modes) turns that on. With `true`, RabbitMQ would forget each message as soon as it had sent it, and we'd be back where we were with the channel.

If the handler throws an exception, we [put the message back in the queue](https://www.rabbitmq.com/docs/confirms#consumer-nacks-requeue), and try again a second later.

{: .talk }

What happens to a message that we can never handle, because there's a bug in our code or something wrong with the message? Follow it through `ReceiveAsync`. We'll fix this in 0204.

Add a method to the `extension` block in `PlumbingExtensions` that connects a message to its handler:

{% example code/src/Cardinal.Plumbing/PlumbingExtensions.cs lines="12-17" %}

## Step 7: The Vehicle Service

Now we can build a service. It's a [**worker**](https://learn.microsoft.com/en-us/dotnet/core/extensions/workers): a program with no web pages, which starts, waits for messages, and handles them.

```powershell
dotnet new worker -o src/Cardinal.VehicleService
dotnet sln add src/Cardinal.VehicleService
dotnet add src/Cardinal.VehicleService package Microsoft.Extensions.Http
dotnet add src/Cardinal.VehicleService reference src/Cardinal.Messages src/Cardinal.Plumbing
```

Delete `Worker.cs`. We've already written what this service does: it's in `VehicleLookupWorker`. First, the retry loop. The next service will need one as well, so it goes in `Cardinal.Plumbing`:

{% example code/src/Cardinal.Plumbing/Retry.cs %}

It's the same loop: three attempts, each more patient than the last, with a longer gap after each failure. Now it doesn't know what it's trying to do. If every attempt fails, it throws the last exception, and the caller decides what that means.

Copy `VehicleReply.cs` from the web app's `Models` folder, and change its namespace:

{% example code/src/Cardinal.VehicleService/VehicleReply.cs %}

Copy `VehicleInformationSettings.cs` from the `Configuration` folder too, and change its namespace. It only needs the `Url` now, because `Retry` has its own settings:

{% example code/src/Cardinal.VehicleService/VehicleInformationSettings.cs %}

And here's the handler:

{% example code/src/Cardinal.VehicleService/LookupVehicleHandler.cs %}

Compare it with the old worker. It asks the same question in the same way, but it never touches the database. It publishes an event, and what happens next is somebody else's business.

"We couldn't find it" is an event too. We've dealt with the command: the answer was no. An exception would put the message back in the queue, and the customer would never hear anything.

Register it, in `Program.cs`:

{% example code/src/Cardinal.VehicleService/Program.cs %}

Its settings come from the web app's `appsettings.json`:

{% example code/src/Cardinal.VehicleService/appsettings.json %}

And tell Aspire to run it, in `AppHost.cs`:

{% example code/src/Cardinal.AppHost/AppHost.cs lines="26-29" exclude_lines="27" %}

## Step 8: Connect the Web App

The web app needs both libraries:

```powershell
dotnet add src/Cardinal.WebApp reference src/Cardinal.Messages src/Cardinal.Plumbing
```

`HomeController` sends a command, instead of adding a message to our own queue:

{% example code/src/Cardinal.WebApp/Controllers/HomeController.cs mark_lines="2-3, 11, 16, 21-22" %}

It looks almost the same, but `SendAsync` doesn't finish until RabbitMQ has the message. The Try Again button in `QuoteController` does it too:

{% example code/src/Cardinal.WebApp/Controllers/QuoteController.cs lines="7-8, 18-24, 61-72" mark_lines="7-8, 23, 63, 69-70" %}

Delete `using Cardinal.WebApp.Background;` from both.

When the answer comes back, the web app saves it. Create a `Handlers` folder:

{% example code/src/Cardinal.WebApp/Handlers/VehicleHandler.cs %}

One class handles all three events, because all three do the same thing: find the quote request, change it, and save. But each message has to be registered separately. That's three lines that belong together, so we'll keep them next to the handler:

{% example code/src/Cardinal.WebApp/Handlers/VehicleHandlerExtensions.cs %}

In `Program.cs`, replace the queue and the worker with these:

{% example code/src/Cardinal.WebApp/Program.cs lines="1, 4, 14-15" mark_lines="1, 4, 14-15" %}

Then delete:

- the whole `Background` folder
- the whole `Configuration` folder, and the lines in `Program.cs` that bind `VehicleInformationSettings`
- `VehicleReply.cs`, from the `Models` folder, and `QuoteRequestExtensions.cs`, from the `Data` folder
- the `VehicleInformation` settings, from `appsettings.json`

The web app doesn't know that the Vehicle Information Service exists any more.

Run the AppHost, and look up `AB12CDE`. The customer can't see any difference. On RabbitMQ's management page, under **Queues and Streams**, there are four queues: one for the command, and one for each event.

### Now Try to Break It

This is what lost the customer in 0201:

1. On the vehicle service's failure dashboard, set the chance of a delay to 100%, and both delays to 4000 milliseconds.
2. Look up a car.
3. While the page says "Finding your car", stop `vehicle-service` on the Aspire dashboard.
4. Look at the `LookupVehicle` queue. There's our message, waiting.
5. Start `vehicle-service` again.

A few seconds later, there's the car. The message was in RabbitMQ, and the vehicle service hadn't acknowledged it. It works the other way round too: stop the web app, and the answer waits in the web app's queue until it's back.

{: .talk }

`HomeController` saves to the database, then sends a message to RabbitMQ. What if the web app stops between those two lines? Would it be better to do them in the other order?

## Step 9: The Valuation Service

When the customer enters their email address, the web app calls the Vehicle Valuation Service, and the customer waits. Moving that into the background was the exercise in 0201.

We could add a `ValueVehicle` command, and send it when we save the email address. But look at what we already have. The valuation service needs to know about the car, and `VehicleFound` contains everything about the car. It can subscribe, and start work before the customer has begun to type.

Two more events, in `Cardinal.Messages`:

{% example code/src/Cardinal.Messages/ValuationMessages.cs %}

And another service:

```powershell
dotnet new worker -o src/Cardinal.ValuationService
dotnet sln add src/Cardinal.ValuationService
dotnet add src/Cardinal.ValuationService package Microsoft.Extensions.Http
dotnet add src/Cardinal.ValuationService reference src/Cardinal.Messages src/Cardinal.Plumbing
```

Delete `Worker.cs`, and add the handler. The request it sends comes from `QuoteController`:

{% example code/src/Cardinal.ValuationService/VehicleFoundHandler.cs %}

{% example code/src/Cardinal.ValuationService/Program.cs %}

{% example code/src/Cardinal.ValuationService/appsettings.json %}

{% example code/src/Cardinal.AppHost/AppHost.cs lines="31-33" %}

We haven't changed the vehicle service. It published an event before, and it publishes the same event now. It has no idea that somebody else is listening. That's what events are for.

### Save It and Show It

The web app needs to know how far we've got, just as it does for the car:

{% example code/src/Cardinal.WebApp/Data/ValuationStatus.cs %}

{% example code/src/Cardinal.WebApp/Data/QuoteRequest.cs lines="46-49" mark_lines="46" %}

Another handler saves the result:

{% example code/src/Cardinal.WebApp/Handlers/ValuationHandler.cs %}

{% example code/src/Cardinal.WebApp/Handlers/ValuationHandlerExtensions.cs %}

Register it in `Program.cs`:

{% example code/src/Cardinal.WebApp/Program.cs lines="16" mark_lines="16" %}

{: .note }

`VehicleFound` goes to two subscribers at once, so `VehicleValued` could arrive before the web app has finished saving the car. That's fine, because the two handlers change different columns, and Entity Framework [only updates the columns we've changed](https://learn.microsoft.com/en-us/ef/core/change-tracking/). Messages can arrive in an order we didn't expect, and it's worth asking what would happen each time.

If the customer gets to the value page first, they need something to look at. It's the page from 0201, with different words, and it uses the same script:

{% example code/src/Cardinal.WebApp/Views/Quote/ValueLookingUp.cshtml %}

If we never get a value, they can still carry on. They probably have a good idea what their car's worth:

{% example code/src/Cardinal.WebApp/Views/Quote/Value.cshtml lines="7-18" mark_lines="8-18" %}

In `QuoteController`, add an action for the script, and choose the right view:

{% example code/src/Cardinal.WebApp/Controllers/QuoteController.cs lines="53-59, 91-100" mark_lines="53-59, 94-95" %}

And now the `Vehicle` action only has to save an email address:

{% example code/src/Cardinal.WebApp/Controllers/QuoteController.cs lines="75-88" %}

Delete `ValuationReply.cs`, and the `VehicleValuation` settings from the web app's `appsettings.json`. There's a new column, so delete `cardinal.db` too.

Try it. By the time we've typed an email address, the value is there. Then make the Vehicle Valuation Service fail every time, on its dashboard at `http://localhost:5237/failures`, and look up another car.

## Step 10: More Than One

One copy of the vehicle service does ten lookups at a time. If that isn't enough, run some more:

{% example code/src/Cardinal.AppHost/AppHost.cs lines="26-29" mark_lines="27" %}

That's all. The three copies share the `LookupVehicle` queue, and RabbitMQ gives each message to one of them. These are called [**competing consumers**](https://www.enterpriseintegrationpatterns.com/patterns/messaging/CompetingConsumers.html). Look up a few cars, and watch the three logs in the Aspire dashboard.

Now set the delay to 4000 milliseconds again, look up several cars in different tabs, and stop one of the three copies while they're all busy. Every customer still gets their car. RabbitMQ sees that the copy has gone, and gives its messages to the other two.

It works for subscribers too. Two copies of the web app would share the web app's queue, and each event would be handled by one of them.

{: .talk }

In 0201 we wondered what would happen with two copies of Cardinal, if each looked for unfinished work when it started. What's the answer now?

{: .talk }

If we run fifty copies of the vehicle service, are we fifty times faster? What about the Vehicle Information Service?

## When Messages Change

Our services share `Cardinal.Messages`, so when we change a message, everything still compiles. That doesn't mean it still works. We can't replace every service at the same instant, and there may be messages in the queue that were sent by the old version.

- **Adding a property is safe, if the receiver can manage without it.** Our JSON serialiser [ignores properties it doesn't recognise](https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/missing-members), and uses the default value for ones that are missing. For a `string`, that's `null`, whatever the compiler thinks.
- **Renaming a property is not safe.** It's the same as removing one and adding another.
- **Changing what a property means is the worst**, because nothing fails. If `EstimatedValue` changed from pounds to pence, every message would still be valid.

If we need a change that isn't safe, we create a new message, such as `VehicleFoundV2`. We publish both until nobody's subscribed to the old one, then delete it.

{: .talk }

Sharing a project is easy when everything's in one repository and one language. What would we do if the valuation service belonged to another team, or was written in Java?

## What It Cost

In 0201, a vehicle lookup was one class in one program. Now it's a command, three events, two programs and a broker, and we've written a small messaging library. In return:

- We can restart or replace any part of it without losing a customer.
- We can run more of the part that's busy.
- We added the valuation service without touching the vehicle service.

There are three problems we haven't solved:

- A message that always fails goes round forever.
- RabbitMQ will sometimes deliver a message twice. If the vehicle service crashes after it publishes an event but before it acknowledges the command, the car is looked up again.
- The web app can save to the database, and then fail to send the message.

None of those matters very much for a vehicle lookup. They'll matter a lot when there's money involved, so 0204 is all about them.

## Tests

The tests start RabbitMQ in a container, so Docker has to be running:

```powershell
dotnet test
```

There's more than one project to test now, so `Cardinal.WebApp.Tests` has become `Cardinal.Tests`. There are three kinds of test in it.

**The web app's tests don't use RabbitMQ.** They have a fake bus, which keeps the messages:

{% example code/tests/Cardinal.Tests/FakeMessageBus.cs %}

`CardinalApp` puts it in place of the real one, and removes the consumers. When a test needs a message to arrive, it gives one to the handler:

{% example code/tests/Cardinal.Tests/CardinalApp.cs lines="81-87" %}

So nothing happens in the background, and no test has to wait to see whether something has finished:

{% example code/tests/Cardinal.Tests/Http/JourneyTests.cs lines="96-102" %}

**The services' tests** give a handler one message, and check what it sends in reply:

{% example code/tests/Cardinal.Tests/Services/LookupVehicleHandlerTests.cs lines="57-63" %}

**The plumbing's tests use a real RabbitMQ**, because a fake one would only tell us whether RabbitMQ works the way we think it does. [Testcontainers](https://dotnet.testcontainers.org/) starts one, and removes it afterwards:

{% example code/tests/Cardinal.Tests/Plumbing/MessagingTests.cs lines="19-28, 51-58" %}

## Exercise: What's Everybody Driving?

The marketing department wants to know which makes of car our customers drive. Build a new service, `Cardinal.PopularCars`, which writes the top five to its log each time somebody looks up a car. Don't change any of the other services. This isn't in the completed code.

### Hints

- Copy the way we built the valuation service. It subscribes to the same event.
- This one doesn't need an `HttpClient`, `Retry`, or any settings.
- Each message gets a new handler, so the handler can't keep count. Put the counts in a class of their own, registered with `AddSingleton`.
- Up to ten messages are handled at once. `ConcurrentDictionary` has an [`AddOrUpdate`](https://learn.microsoft.com/en-us/dotnet/api/system.collections.concurrent.concurrentdictionary-2.addorupdate) method.
- Stop the service, look up a few cars, and start it again. Does it catch up? Does it remember what it had counted before?
- For a bigger challenge: run three copies with `WithReplicas(3)`. What's wrong with the top five now?

## Next

The vehicle and its value are in the background, and they survive a restart. The quotes still aren't, and they're the slowest part: three insurers, called one after another, while the customer waits. In the next episode, we'll ask all three at once.
