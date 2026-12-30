---
title: "0102: A Naïve Implementation"
summary: "A synchronous monolith that works beautifully, right up until it doesn't."
nav_order: 102
parent: "Chapter 1: Introduction"
has_children: true
body_class: draft
---

# 0102: A Naïve Implementation

A synchronous monolith that works beautifully, right up until it doesn't.

This episode is a tour of the first version of Cardinal. It's one [ASP.NET MVC](https://learn.microsoft.com/en-us/aspnet/core/mvc/overview) web application, and it does everything the customer asks for while the customer waits: it calls every external service, saves to the database and sends the emails, all inside controller methods. We'll build on this code for the rest of the series, so it's worth knowing your way around it.

{: .warning }

This is how not to do it. The business logic is in the controllers, every call blocks a thread, and nothing handles errors. We've done that on purpose.

## Running It

Cardinal needs all six external services, and a mail server. The quickest way to start them all is with [Docker](https://docs.docker.com/compose/), from the `external-services/code` folder in the repository:

```powershell
docker compose up --build
```

{: .note }

On [Rancher Desktop](https://docs.rancherdesktop.io/), set **Preferences → Container Engine** to `dockerd (moby)`. If `docker compose` can't find `dockerDesktopLinuxEngine`, it's still using Docker Desktop's [context](https://docs.docker.com/engine/manage-resources/contexts/): switch back with `docker context use default`.

See [External Services]({{ '/external-services/' | relative_url }}) for what each one does, and how to run them without Docker.

The mail server is [Mailpit](https://mailpit.axllent.org/), which accepts every message and shows it on a web page instead of delivering it. If you're not using Docker, install Mailpit and run `mailpit` in a console window of its own.

Now start Cardinal, from this episode's `code` folder:

```powershell
dotnet run --project src/Cardinal.WebApp
```

| What | Where |
|---|---|
| Cardinal | `http://localhost:5042` |
| The emails it sends | `http://localhost:8025` |

Every address and password is in [`appsettings.json`](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/configuration/). These are made-up credentials for simulated services; real ones never belong in a file like this.

{% example code/src/Cardinal.WebApp/appsettings.json lines="9-41" %}

{: .talk }

We need eight programs running before we can test one. What happens to a new developer on their first day? We'll come back to this when we add Aspire.

## The Journey

| Page | What happens when the customer clicks the button |
|---|---|
| `/` | Look up the car with the Vehicle Information Service, and save it |
| `/quote/{id}/vehicle` | Save the customer's email address, and value the car with the Vehicle Valuation Service |
| `/quote/{id}/value` | Save the car's value, which the customer can correct |
| `/quote/{id}/driver` | Save the driver's details |
| `/quote/{id}/cover` | Save the cover, get a quote from every insurer, save the quotes and send the email |
| `/quote/{id}/quotes` | Create a payment session, and send the customer away to pay |
| `/payment/{id}/complete` | Nothing to click: when the customer comes back from paying, check the payment, activate the policy, email a confirmation and show the policy number |

Try it with the registration number `AB12CDE`. To see an insurer say no, choose a provisional licence or a car worth more than £75,000.

## Where the State Lives

One row in the database holds everything the customer has told us. Each page fills in a few more columns, so most of them can be null:

{% example code/src/Cardinal.WebApp/Data/QuoteRequest.cs %}

There's more than one way to write a registration number: `AB12CDE`, `AB12 CDE` or `ab12 cde`. `Registration` tidies up whatever we give it, so we only ever save capital letters with no spaces. [`field`](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/keywords/field) is the value that the property stores, so we don't have to declare a field of our own.

The row's ID is in the URL of every page. There's no session and no cookie to keep track of, and the link in the customer's email works in any browser.

Each insurer's answer is a `Quote`:

{% example code/src/Cardinal.WebApp/Data/Quote.cs %}

Every string has a maximum length. [SQLite](https://www.sqlite.org/) ignores these, but most databases don't, so the [forms enforce the same limits](https://learn.microsoft.com/en-us/aspnet/core/mvc/models/validation): a customer whose name is too long gets a message, not an error page.

The database is SQLite, [held in memory](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/in-memory-databases). There's nothing to install and every run starts clean, but when the application stops, everything is gone. `Program.cs` holds one connection open, because the database disappears when its last connection closes:

{% example code/src/Cardinal.WebApp/Program.cs %}

{: .talk }

Anybody who has the URL can see the quotes. The IDs are random GUIDs, so nobody can guess one, but customers forward emails and share screenshots. Is that good enough for an insurance quote?

## Looking Up a Car

The home page is the simplest example of a pattern we'll see on every page: call a service, wait for it, save the result and redirect.

{% example code/src/Cardinal.WebApp/Controllers/HomeController.cs %}

The service's address comes from `appsettings.json`. `Program.cs` [binds](https://learn.microsoft.com/en-us/dotnet/core/extensions/configuration#binding) the `VehicleInformation` section to a class, and registers it as a [singleton](https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection/service-lifetimes#singleton), so the controller can ask for a `VehicleInformationSettings`:

{% example code/src/Cardinal.WebApp/Configuration/VehicleInformationSettings.cs %}

We could look up `"VehicleInformation:Url"` by name instead, but if we got the name wrong, we'd only find out when a customer looked up a car. The compiler checks the name of a property.

`GetVehicle` calls the service, and does nothing else. Copying the reply into our quote request is a separate job, so it has a method of its own:

{% example code/src/Cardinal.WebApp/Data/QuoteRequestExtensions.cs %}

It's an [extension method](https://learn.microsoft.com/en-us/dotnet/csharp/programming-guide/classes-and-structs/extension-methods), so we can write `quoteRequest.UpdateFromVehicleReply(reply)`, but the `QuoteRequest` class itself doesn't have to know anything about the service.

The service has its own names for fuels, such as "Hybrid Electric (Clean)". Every insurer has different ones, so we turn the service's name into one of ours as soon as we get it:

{% example code/src/Cardinal.WebApp/Data/FuelType.cs %}

There's an `Other`, because it isn't our list. If the service adds a new fuel tomorrow, the customer can still get a quote. The [converter](https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/customize-properties#enums-as-strings) sends the name, not a number, when we pass the fuel on to the Vehicle Valuation Service.

[`HttpClient.Send`](https://learn.microsoft.com/en-us/dotnet/api/system.net.http.httpclient.send) is the blocking version of `SendAsync`. The thread that's handling the request stops here, and does nothing until the service replies.

If the service says the registration number is invalid, that's an answer: `GetVehicle` returns null, and we show a message on the form. Anything else, such as a `500` or a timeout, is an exception, and nobody catches it.

When that happens, the customer gets a page that says "Sorry, something went wrong", and not much else. We can see more: a small grey link at the bottom, "Show error details", opens the full exception and its stack trace, with the lines from our own code in bold.

{: .warning }

The link is there because this is a workshop. A stack trace tells an attacker which libraries we use and how our code fits together, so a real site writes it to a log and never shows it to a customer.

## Getting the Quotes

This is the most important method in the application, and the one that causes the most trouble later. When the customer clicks Get My Quotes, it asks three insurers for a price, one after another, saves the answers and sends an email:

{% example code/src/Cardinal.WebApp/Controllers/QuoteController.cs lines="144-189" %}

Each insurer has a method of its own, because no two of them agree about anything. Aardvark wants JSON, a username and password, and the engine size in litres:

{% example code/src/Cardinal.WebApp/Controllers/QuoteController.cs lines="200-267" %}

Bullfrog wants XML, a [bearer token](https://datatracker.ietf.org/doc/html/rfc6750) and British dates. It doesn't reply with a price, either: it replies with a reference, and we have to keep asking until the price is ready:

{% example code/src/Cardinal.WebApp/Controllers/QuoteController.cs lines="269-356" %}

Capybara wants us to get an [OAuth token](https://oauth.net/2/grant-types/client-credentials/) first, then send money in pence and licence history in months:

{% example code/src/Cardinal.WebApp/Controllers/QuoteController.cs lines="358-433" %}

{: .talk }

We're turning the same facts into three different formats. If a fourth insurer joins, how much of this file changes? And how would we test one insurer's format without calling the other two?

## Sending the Email

The controller writes each email, and `MailKitMailSender` uses [MailKit](https://github.com/jstedfast/MailKit) to deliver it. That's one more server the customer has to wait for:

{% example code/src/Cardinal.WebApp/Email/MailKitMailSender.cs %}

{: .talk }

The quotes are already saved when we send the email. If the mail server is down, what does the customer see? What will they do next, and what happens when they do?

## Buying a Policy

Customers don't give Cardinal their card details. We create a session with the payment service, send the customer there to pay, and the payment service sends them back:

{% example code/src/Cardinal.WebApp/Controllers/PaymentController.cs lines="26-104" %}

`Complete` does the work that matters. It checks that the customer has really paid, tells the insurer to activate the policy, saves the policy number, and emails the customer a confirmation.

The email comes last, so if the mail server is down, the customer sees an error page, but their policy is active and we have a record of it.

{: .talk }

Read `Complete` again, and think about the order things happen in. The customer has already paid when it starts. What if the insurer's service is down? What if the customer closes the tab before the payment service sends them back? And what if they refresh the "You're insured" page?

## What Happens While We Wait

Bullfrog takes about three seconds to work out a price, so Get My Quotes takes at least that long when everything is working. For all of that time:

- the customer is looking at a page that isn't doing anything
- one of the server's threads is asleep, or waiting for a network connection
- nothing has been saved except the customer's answers.

Threads aren't free, and the [thread pool](https://learn.microsoft.com/en-us/dotnet/standard/threading/the-managed-thread-pool) adds new ones slowly. With enough customers waiting for quotes, there are no threads left for anybody else, and even the home page stops responding. The processor has almost nothing to do while this happens.

{: .talk }

Would [`async` and `await`](https://learn.microsoft.com/en-us/dotnet/csharp/asynchronous-programming/) fix this? They'd give the threads back while we wait, so the home page would keep working. But the customer would still wait just as long, and one failure would still lose everything. `async` makes better use of the server; it doesn't change the design.

## Tests

```powershell
dotnet test
```

The tests don't need the external services or Mailpit. They run the real application in memory, with a database for each test, and replace two things: `IMailSender`, and every HTTP request. [JustEat.HttpClientInterception](https://github.com/justeattakeaway/httpclient-interception) catches each request before it reaches the network, and sends back the reply we've set up for it. A request we haven't set up is an exception, so a test can never call a real service by accident.

{% example code/tests/Cardinal.WebApp.Tests/CardinalApp.cs lines="16-42" %}

There are two kinds of test. **Controller tests** call one action method directly, and check what it saved and what it sent. **HTTP tests** send real requests through routing, validation, controllers and views, and one of them makes the whole journey from a registration number to a policy.

These three tests describe behaviour we don't want. They pass:

{% example code/tests/Cardinal.WebApp.Tests/Http/JourneyTests.cs lines="89-128" %}

{: .talk }

Is it a good idea to write tests for the wrong behaviour? These tell us exactly what the application does today, and they'll fail when we fix it.

## Next

With every service online, it all works. In the next episode, we'll start breaking things.
