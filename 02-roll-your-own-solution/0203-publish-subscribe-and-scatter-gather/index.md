---
title: "0203: Publish/Subscribe and Scatter-Gather"
summary: "We ask every insurer for a quote at the same time, gather the answers, and show each one as it arrives."
nav_order: 203
parent: "Chapter 2: Roll Your Own"
has_children: true
body_class: draft
---

# 0203: Publish/Subscribe and Scatter-Gather

We ask every insurer for a quote at the same time, gather the answers, and show each one as it arrives.

## What We'll Cover

- Publishing a quote request once, in Cardinal's own format
- One subscriber per insurer: Aardvark, Bullfrog and Capybara
- Message translators: each insurer's format, authentication and status codes in, one kind of quote out
- The aggregator: gathering replies, and deciding when we've waited long enough
- Live updates with SignalR: each quote appears on screen as we receive it
- Emailing the quotes, with a link so the customer can come back to them
- Retrieve My Quotes: finding a customer's quotes by email address

## The Problem

When the customer clicks Get My Quotes, the `Cover` action asks Aardvark, then Bullfrog, then Capybara, and then it sends an email. The customer waits for all of it. Bullfrog takes a few seconds even on a good day.

If any one of them fails, it's worse. Turn on some server errors on Capybara's failure dashboard, `http://localhost:5240/failures`, and ask for quotes. Aardvark and Bullfrog both gave us a price, and the customer sees a sad cardinal.

We want to ask all three at once, show each answer as soon as we have it, and not mind if somebody doesn't reply. This pattern is called [**scatter-gather**](https://www.enterpriseintegrationpatterns.com/patterns/messaging/BroadcastAggregate.html):

```mermaid
flowchart LR
  W[Web app] -- QuoteRequested --> X[Exchange]
  X --> A[Aardvark service]
  X --> B[Bullfrog service]
  X --> C[Capybara service]
  A -- QuoteReceived --> G[Aggregator]
  B -- QuoteReceived --> G
  C -- QuoteDeclined --> G
  G --> E[Email and web page]
```

Scattering is easy: publish one event, with three subscribers. We already know how to do that. Gathering is harder, because somebody has to decide when we've finished.

## Step 1: Ask in Our Own Words

Every insurer needs the same information, and every one of them wants it in a different format. We'll publish it once, in ours.

The licence and cover types are part of what we're asking, so `LicenceType.cs` and `CoverType.cs` follow `FuelType.cs` from the web app's `Data` folder to `Cardinal.Messages`. They get a new namespace, and the same converter as `FuelType`:

{% example code/src/Cardinal.Messages/CoverType.cs %}

{: .note }

Without the converter, `Comprehensive` would be sent as `0`. That works until somebody adds a new value at the top of the list, and every message in the queue changes its meaning. Names are safer than numbers.

`CoverForm` and `DriverForm` need `using Cardinal.Messages;`, and so do the views:

{% example code/src/Cardinal.WebApp/Views/_ViewImports.cshtml mark_lines="1" %}

Now the messages:

{% example code/src/Cardinal.Messages/QuoteMessages.cs %}

Pounds, years, cc and British spelling. This is called a [**canonical data model**](https://www.enterpriseintegrationpatterns.com/patterns/messaging/CanonicalDataModel.html), which is a grand name for "we picked one format, and everybody translates to and from it". With three insurers, there are three translations. If every part of Cardinal knew about every insurer's format, there would be far more.

`RoundId` is a [**correlation identifier**](https://www.enterpriseintegrationpatterns.com/patterns/messaging/CorrelationIdentifier.html). Three answers will come back, at any time and in any order, mixed up with the answers to other customers' questions. Every reply includes the `RoundId` from the request, so we know which question it answers.

There are three possible replies. "No" is an answer, so `QuoteDeclined` isn't a failure. `QuoteFailed` means we tried, and never found out.

{: .talk }

Why not use the quote request's ID, as we did for the vehicle? Think about what happens when a customer gets three quotes, then goes back and changes their cover.

## Step 2: One Subscriber for Each Insurer

We need a service for each insurer. It receives `QuoteRequested`, asks its insurer, and publishes the answer.

We could put all three in one program. But then we couldn't stop one of them, or run more copies of the slow one, without affecting the others. So they'll be three separate programs. They have a lot in common, though, and that can go in a class library:

```powershell
dotnet new classlib -o src/Cardinal.Insurers.Common
dotnet sln add src/Cardinal.Insurers.Common
dotnet add src/Cardinal.Insurers.Common package Microsoft.Extensions.Http
dotnet add src/Cardinal.Insurers.Common reference src/Cardinal.Messages src/Cardinal.Plumbing
```

### What They Share

Delete `Class1.cs`. The only thing that differs between insurers is how we talk to them, so put that behind an interface:

{% example code/src/Cardinal.Insurers.Common/IInsurer.cs %}

Then the handler is the same for all of them:

{% example code/src/Cardinal.Insurers.Common/QuoteRequestedHandler.cs %}

It has the same shape as the last two handlers: try, retry, and publish an event whatever happens.

All three programs will start in the same way, so that goes in here too. Each one only has to say which insurer it's for:

{% example code/src/Cardinal.Insurers.Common/InsurerExtensions.cs %}

### Aardvark

Now the first of the three services:

```powershell
dotnet new worker -o src/Cardinal.Insurers.Aardvark
dotnet sln add src/Cardinal.Insurers.Aardvark
dotnet add src/Cardinal.Insurers.Aardvark reference src/Cardinal.Insurers.Common
```

Delete `Worker.cs`, and add the only class that this service needs:

{% example code/src/Cardinal.Insurers.Aardvark/AardvarkInsurer.cs %}

It's `GetAardvarkQuote`, from `QuoteController`, with two changes. It reads from a message instead of the database, and it's asynchronous, so it doesn't hold a thread while it waits.

This is a [**message translator**](https://www.enterpriseintegrationpatterns.com/patterns/messaging/MessageTranslator.html). Everything strange about Aardvark is in this project: litres, capital letters, and saying no with a 422. Nothing outside it needs to know.

`Program.cs` hasn't got much left to do:

{% example code/src/Cardinal.Insurers.Aardvark/Program.cs %}

Copy Aardvark's address and password from the web app's settings. The web app still needs its own copy for now, because it's still the one that activates policies.

{% example code/src/Cardinal.Insurers.Aardvark/appsettings.json %}

Two attempts, not three, and a longer timeout. The worst case is 8 + 1 + 16 = 25 seconds, and we'll see why that number matters in Step 6.

### Bullfrog and Capybara

Create `Cardinal.Insurers.Bullfrog` and `Cardinal.Insurers.Capybara` in the same way. `Program.cs` is the same, apart from the names. So are the settings, with each insurer's own address and password. Aardvark's service has never heard of Bullfrog's token, and now it can't lose it.

{% example code/src/Cardinal.Insurers.Bullfrog/BullfrogInsurer.cs %}

{% example code/src/Cardinal.Insurers.Capybara/CapybaraInsurer.cs %}

Bullfrog needs a few seconds even when it's working, and that's why the timeout is so long. Each service has its own, so we could make the other two shorter.

{: .talk }

Three programs share one library. If we fix a bug in Aardvark's translator, we deploy one service. If we fix a bug in `QuoteRequestedHandler`, how many do we deploy? What happens if we only do two of them? When would it be better to copy the code?

### Three Programs, Three Queues

Now `AppHost.cs`:

{% example code/src/Cardinal.AppHost/AppHost.cs lines="35-39, 49-54" mark_lines="35-37, 49-54" %}

In 0202, three copies of the vehicle service shared a queue, so each message went to one of them. Now we want the opposite: every message has to go to all three. The difference is the name of the queue. Our consumer names it after the program. Three copies of one program have one queue between them, and three different programs have one each.

{: .talk }

We haven't written a line of code to say which of those we want. It depends on the names of our projects. What would the customer see if all three insurers' services had the same name? What if somebody renames one, while there are messages in its queue?

## Step 3: A Round of Quotes

The web app needs to remember that it's asked a question, and is waiting for answers. Each time we ask, that's a **round**:

{% example code/src/Cardinal.WebApp/Data/QuoteRound.cs %}

A quote belongs to a round, and it can now be a failure as well as a price or a refusal:

{% example code/src/Cardinal.WebApp/Data/QuoteStatus.cs %}

{% example code/src/Cardinal.WebApp/Data/Quote.cs lines="5-24" mark_lines="5, 11-12, 14, 19, 21" %}

A quote request now has rounds, instead of a single list of quotes:

{% example code/src/Cardinal.WebApp/Data/QuoteRequest.cs lines="73" mark_lines="73" %}

{% example code/src/Cardinal.WebApp/Data/CardinalDbContext.cs mark_lines="7" %}

Those are new tables and columns, so delete `cardinal.db`.

### Scatter

The settings say which insurers we're expecting to hear from, and how long we'll wait:

{% example code/src/Cardinal.WebApp/appsettings.json lines="13-16" mark_lines="13-15" %}

Now the `Cover` action can save a round, publish one event, and let the customer go:

{% example code/src/Cardinal.WebApp/Controllers/QuoteController.cs lines="154-200" mark_lines="154, 170-178, 180-198" %}

Delete everything that used to follow it: the calls to the insurers, and the email. Delete `GetAardvarkQuote`, `GetBullfrogQuote` and `GetCapybaraQuote` too, and `snakeCase`. The controller doesn't need an `HttpClient` or a mail sender any more, so its constructor gets shorter:

{% example code/src/Cardinal.WebApp/Controllers/QuoteController.cs lines="10-16" mark_lines="11-15" %}

That's about 230 lines gone. In the `Models` folder, delete the four records that only quotes used: `AardvarkQuoteReply`, `CapybaraQuotation`, `CapybaraMoney` and `CapybaraDecline`.

### Show What We've Got

The quotes page has to cope with a round that isn't finished. It shows the latest one:

{% example code/src/Cardinal.WebApp/Controllers/QuoteController.cs lines="203-209, 219-226" mark_lines="204-208, 219-225" %}

The table moves to [a view of its own](https://learn.microsoft.com/en-us/aspnet/core/mvc/views/partial), because soon we'll want to fetch it without the rest of the page:

{% example code/src/Cardinal.WebApp/Views/Quote/_QuoteList.cshtml %}

Every insurer has a row from the start, whether or not we've heard from them. That's why a round keeps their names, and not just how many there are. If somebody hasn't answered, there are two possibilities: we're still waiting, or we've given up.

While we're waiting, there's a spinner. It's a few lines at the end of `site.scss`:

{% example code/src/Cardinal.WebApp/Styles/site.scss lines="279-300" mark_lines="279-300" %}

{: .talk }

When we publish an event, we're not supposed to know who's listening. Now the web app has a list of names. If we add a fourth insurer and forget to change the settings, what does the customer see? Where else could the list come from?

What's left in `Quotes.cshtml` is everything around it:

{% example code/src/Cardinal.WebApp/Views/Quote/Quotes.cshtml exclude_lines="24-27" mark_lines="1, 4, 9-10, 13-22" %}

The `<div>` has two [`data-` attributes](https://developer.mozilla.org/en-US/docs/Web/HTML/How_to/Use_data_attributes) that nothing uses yet. `Url.Action` doesn't need the `QuoteList` action to exist.

Run it, and ask for some quotes. The page appears at once, with all three insurers and a spinner next to each. They'll spin for ever. The three services are getting quotes and publishing them, and nobody's listening.

## Step 4: Somewhere to Send the News

When a quote arrives, we'll want to tell the customer's browser. In 0201 the browser asked the server once a second whether anything had changed. [SignalR](https://learn.microsoft.com/en-us/aspnet/core/signalr/introduction) keeps a connection open, so the server can say so.

It's part of ASP.NET Core, so there's no package to install. We need a [**hub**](https://learn.microsoft.com/en-us/aspnet/core/signalr/hubs), which is like a controller for connections:

{% example code/src/Cardinal.WebApp/Hubs/QuotesHub.cs %}

A browser calls `Watch` to say which customer's page it's showing, and we put it in a [**group**](https://learn.microsoft.com/en-us/aspnet/core/signalr/groups) with that ID. A customer with two tabs open has two connections in the same group.

Set it up in `Program.cs`:

{% example code/src/Cardinal.WebApp/Program.cs lines="5, 16, 44" mark_lines="5, 16, 44" %}

## Step 5: Gather

Now, the [**aggregator**](https://www.enterpriseintegrationpatterns.com/patterns/messaging/Aggregator.html). It collects the answers, and decides when we've got enough. Create a `Quotes` folder:

{% example code/src/Cardinal.WebApp/Quotes/QuoteAggregator.cs exclude_lines="41-53" %}

Follow one answer through `AddAsync`:

1. Find the round it belongs to, and save the quote.
2. Count the quotes in that round. If everybody's answered, complete it.
3. Tell any browser that's watching.

**`CompleteAsync`** looks more complicated than it should be. Imagine that Aardvark's and Capybara's quotes arrive at the same moment, and they're the last two. We handle them at the same time. Both are saved, both handlers count three quotes, and both decide that the round is complete. The customer gets two emails.

So we don't ask "is it complete?" and then complete it. We do both [in one statement](https://learn.microsoft.com/en-us/ef/core/saving/execute-insert-update-delete), and check how many rows changed. SQL Server, PostgreSQL and SQLite all promise that only one of the two will change that row. That one sends the email.

The email used to be written during a request, so `Url.Action` knew our address. Now there's no request, and we have to say what it is:

{% example code/src/Cardinal.WebApp/appsettings.json lines="12" mark_lines="12" %}

A handler passes each kind of answer to the aggregator:

{% example code/src/Cardinal.WebApp/Handlers/QuoteHandler.cs %}

{% example code/src/Cardinal.WebApp/Handlers/QuoteHandlerExtensions.cs %}

And `Program.cs` registers it all:

{% example code/src/Cardinal.WebApp/Program.cs lines="6, 20-21" mark_lines="6, 20-21" %}

Run it, ask for quotes, and keep refreshing the page. The answers arrive one at a time, and Bullfrog is always last. When all three are there, the email appears in Mailpit, at `http://localhost:8025`.

Now try what broke it before: turn on server errors for Capybara. Aardvark and Bullfrog are fine, and Capybara's row says "Sorry, we couldn't get an answer".

{: .talk }

We mark the round as complete, then send the email. What if the web app stops between the two? What if we did them the other way round? In 0204 we'll find a better answer than either.

## Step 6: How Long Is Long Enough?

Stop `capybara-quotes` on the Aspire dashboard, and ask for quotes. We get two, and then we wait for a third that isn't coming. No email either.

`QuoteFailed` can't help. The program that would have published it isn't running. When we're waiting for somebody else, we can't rely on them to tell us that they're not going to answer. We have to decide for ourselves when to stop.

Every round already has a deadline. Add a method to the aggregator that finds the ones we've missed:

{% example code/src/Cardinal.WebApp/Quotes/QuoteAggregator.cs lines="41-53" %}

And something to call it:

{% example code/src/Cardinal.WebApp/Quotes/QuoteDeadlineWorker.cs %}

{% example code/src/Cardinal.WebApp/Program.cs lines="22" mark_lines="22" %}

The deadline is in the database, not in a timer in memory. If we restart the web app while a customer's waiting, the round is still there, and so is its deadline.

Try again. After thirty seconds, the customer gets an email with two quotes. Refresh the page, and it says that Capybara didn't answer in time. Start `capybara-quotes`, and refresh the page: there's the third. It was waiting in the queue. We save a late quote, because the customer might still be looking, but we don't send a second email.

Thirty seconds is a decision about the business, not about the code. It's a little longer than the 25 seconds that an insurer's service needs to try everything it can. If it were shorter, we'd give up while there was still a chance.

{: .talk }

We wait for every insurer, or for thirty seconds. What other rules could we have? The first two answers? Ten seconds, unless there's nothing at all? Who should decide?

## Step 7: Live on the Page

The customer shouldn't have to keep refreshing. We need SignalR's [JavaScript library](https://learn.microsoft.com/en-us/aspnet/core/signalr/javascript-client). It comes from npm, as a package called `@microsoft/signalr`. Copy `dist/browser/signalr.min.js` from it into `wwwroot/lib/signalr`:

```powershell
npm pack @microsoft/signalr
tar -xf (Get-Item microsoft-signalr-*.tgz)
mkdir src/Cardinal.WebApp/wwwroot/lib/signalr
copy package/dist/browser/signalr.min.js src/Cardinal.WebApp/wwwroot/lib/signalr
```

Then delete the `.tgz` file and the `package` folder.

Here's our script:

{% example code/src/Cardinal.WebApp/wwwroot/js/quotes.js %}

We could have sent the quote itself through SignalR. Instead, we send "something's changed", and the browser asks for the list. That's one more request, but it means:

- The table is always drawn by the same Razor view, not once in C# and again in JavaScript.
- If the browser misses a message, or gets one twice, it makes no difference.

There's a gap to watch out for. A quote could arrive after we've sent the page, but before the script has connected. That's why `watch` refreshes the list as soon as it's connected, and again if the connection drops and comes back.

Add an action that returns only the table:

{% example code/src/Cardinal.WebApp/Controllers/QuoteController.cs lines="211-217" mark_lines="211-216" %}

And add the scripts to `Quotes.cshtml`:

{% example code/src/Cardinal.WebApp/Views/Quote/Quotes.cshtml lines="24-27" mark_lines="24-27" %}

Ask for quotes, and watch each spinner turn into an answer.

{: .talk }

With two copies of the web app, a customer's browser is connected to one of them. RabbitMQ might give their quote to the other. What happens then? Look up SignalR's [**backplane**](https://learn.microsoft.com/en-us/aspnet/core/signalr/scale). Would it be a disaster if we didn't have one?

## Step 8: Retrieve My Quotes

Every quotes page has a link that nobody could guess, and we email it to the customer. If they've lost the email, they should be able to ask for it again.

It would be easy to ask for an email address and show the quotes. But then anybody who knew your email address could see your name, your car, and how much it's worth. So we'll send the link to that address instead. Only somebody who can read the email can follow it.

{% example code/src/Cardinal.WebApp/Models/RetrieveForm.cs %}

{% example code/src/Cardinal.WebApp/Controllers/RetrieveController.cs %}

Whether we find anything or not, the customer sees the same page. If it said "we don't know that address", anybody could use it to find out who our customers are.

{% example code/src/Cardinal.WebApp/Views/Retrieve/Index.cshtml %}

{% example code/src/Cardinal.WebApp/Views/Retrieve/Sent.cshtml %}

And a link in the menu, in `_Layout.cshtml`:

{% example code/src/Cardinal.WebApp/Views/Shared/_Layout.cshtml lines="16-20" mark_lines="18" %}

{: .talk }

There's still a clue. If we find some quotes, we send an email before we show the page, so it takes slightly longer. How could we make the two take the same time?

## What It Cost

The quotes page appears at once, one bad insurer can't spoil it for the others, and adding a fourth insurer means one more small service, and its name in the settings. We've also got some new problems:

- **The customer can click twice.** They always could. The difference is that each click is now a round, so all three insurers are asked twice, and the customer gets two emails.
- **RabbitMQ can deliver a quote twice.** Then there are two Aardvarks in the database. Worse, the aggregator counts answers, so two from Aardvark and one from Bullfrog looks like three, and we send the email without Capybara.
- **A crash at the wrong moment loses an email**, because we complete the round first.

They're all the same problem, really. We've been assuming that everything happens exactly once.

## Tests

```powershell
dotnet test
```

The old tests checked that `QuoteController` sent each insurer the right thing. They've moved to `InsurerTests`, almost unchanged, because the translators still have to do it. `QuoteController`'s test is now much simpler. It publishes one message:

{% example code/tests/Cardinal.Tests/Controllers/QuoteControllerTests.cs lines="64-83" %}

The aggregator's tests give it answers, one at a time, and see what it does:

{% example code/tests/Cardinal.Tests/Quotes/QuoteAggregatorTests.cs lines="30-38, 50-59" %}

Waiting thirty seconds for a deadline would make a very slow test, so this one saves a round whose deadline has already passed. The test calls `CompleteOverdueRoundsAsync` itself, because `CardinalApp` doesn't start our background workers.

`Clicking_twice_asks_every_insurer_twice` describes something we don't want. We'll fix it, and the test, in the next episode.

## Exercise: No More Polling

"Finding your car" still asks the server once a second whether anything has changed. Use SignalR instead. This isn't in the completed code.

### Hints

- `VehicleHandler` knows when there's news. It can ask for an [`IHubContext<QuotesHub>`](https://learn.microsoft.com/en-us/aspnet/core/signalr/hubcontext), as the aggregator does.
- Send the message after `SaveChangesAsync`, not before. Why does the order matter?
- `Watch` takes a quote request's ID, so you can use the same hub. Send a message with a different name, such as `VehicleChanged`.
- `vehicle-lookup.js` reloads the page when there's an answer. Keep that, and replace the part that decides when.
- The car might be found before the browser has connected. Check the status once, straight after calling `Watch`.
- The view needs `signalr.min.js` as well, and somewhere to keep the ID.
- The "Valuing your car" page uses the same script. Does it still work?

## Next

Three things can go wrong, and all of them come from assuming that each message is sent, delivered and handled exactly once. In the next episode, we'll stop assuming.
