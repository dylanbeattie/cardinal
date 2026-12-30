---
title: "0201: Background Work and Retries"
summary: "We take the slow vehicle lookup out of the request, retry it with backoff, and keep the UI responsive while we wait."
nav_order: 201
parent: "Chapter 2: Roll Your Own"
has_children: true
body_class: draft
---

# 0201: Background Work and Retries

We take the slow vehicle lookup out of the request, retry it with backoff, and keep the UI responsive while we wait.

## What We'll Cover

- Why the request thread is the wrong place to wait for a slow service
- Moving the vehicle lookup into a `BackgroundService`, fed by a `Channel`
- A responsive front end: show progress while the lookup is still running
- Retries with exponential backoff: timeouts at 5, 10 and 20 seconds
- What we've lost: work in memory disappears when the process restarts
- Exercise: apply the same patterns to the Vehicle Valuation Service

## The Problem

In [0103]({{ '/01-introduction/0103-how-it-all-goes-wrong/' | relative_url }}), we made the Vehicle Information Service slow. The customer clicked Find My Car, looked at a page that wasn't doing anything for ten seconds, and then met the sad cardinal. We kept no record that they'd ever visited.

There are three separate problems here:

1. The customer has to wait for a service that has nothing to do with them.
2. We save nothing until the service replies, so if it doesn't, we lose the customer.
3. We only try once.

We'll fix them in small steps. The application builds after every step, and we can run most of them to see what's changed.

To follow along, start the external services from `external-services/code`:

```powershell
docker compose up --build
```

Run Cardinal from this episode's `code` folder, and restart it after each step:

```powershell
dotnet run --project src/Cardinal.WebApp
```

Keep the [failure dashboard]({{ '/external-services/failure-simulator' | relative_url }}) for the Vehicle Information Service open at `http://localhost:5236/failures`. We'll use it a lot.

## Step 1: Make Room for a Car We Haven't Found Yet

We want to save the customer's registration number as soon as they give it to us, before we know anything else about the car. `QuoteRequest` can already do that, because all the car's details are optional.

But if they're missing, we need to know why. Are we still looking? Did the lookup fail? A new enum says how far we've got:

{% example code/src/Cardinal.WebApp/Data/VehicleLookupStatus.cs %}

`Pending` comes first, so it's the default: that's where every new request starts.

Now add it to `QuoteRequest`:

{% example code/src/Cardinal.WebApp/Data/QuoteRequest.cs lines="8-21" mark_lines="17-18" %}

Nothing looks different when we run this. We've only made it possible to say why we don't have a car.

{: .talk }

In 0102, every quote request had a car by the time we saved it. Now some of them don't, and the compiler can't tell which. Any code that uses `Make` has to know whether the lookup has finished. How else could we model a request that's waiting for its car?

## Step 2: Somewhere to Put the Work

The controller is going to say "somebody please look up this car", and carry on. That needs two things: a message that says what to do, and somewhere to put it.

The message only needs the ID of the quote request, because everything else is in the database:

{% example code/src/Cardinal.WebApp/Background/VehicleLookupRequest.cs %}

.NET already has somewhere to put it. A [`Channel<T>`](https://learn.microsoft.com/en-us/dotnet/core/extensions/channels) is a queue in memory: one part of our code writes to it, another part reads from it, and neither has to wait for the other. We'll put one inside a class of our own, so the rest of the code only has to know that it's a queue:

{% example code/src/Cardinal.WebApp/Background/VehicleLookupQueue.cs %}

Register it in `Program.cs`:

{% example code/src/Cardinal.WebApp/Program.cs lines="1-21" exclude_lines="20" mark_lines="1, 19" %}

It's a singleton because the code that writes to the queue and the code that reads from it must share the same one.

{: .talk }

This queue holds a hundred messages. When it's full, `Enqueue` returns `false`, and nothing in our code checks. What would the customer see? Should they wait, or should we turn them away? An [unbounded channel](https://learn.microsoft.com/en-us/dotnet/core/extensions/channels#unbounded-creation-patterns) would never be full, but what would happen if customers kept arriving faster than we could look up their cars?

## Step 3: Something to Do the Work

A [`BackgroundService`](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/host/hosted-services#backgroundservice-base-class) starts when the application starts, and runs until it stops. Ours will read messages from the queue, one after another, and look up each car. It's a new class, `VehicleLookupWorker`:

{% example code/src/Cardinal.WebApp/Background/VehicleLookupWorker.cs lines="1-17" %}

We'll add four methods to it. The first is the one that `BackgroundService` calls for us:

{% example code/src/Cardinal.WebApp/Background/VehicleLookupWorker.cs lines="18-22" %}

This loop never finishes. When the queue is empty, it waits for the next message, without using a thread. `stoppingToken` is [cancelled](https://learn.microsoft.com/en-us/dotnet/standard/threading/cancellation-in-managed-threads) when the application shuts down.

It looks up one car at a time, on purpose. We're assuming that the Vehicle Information Service is one big program: while one request is delayed, the others are stuck behind it. Asking about several cars at once wouldn't get us any answers sooner.

Next, `LookupAsync` deals with one message. It loads the request, finds the car, and saves the result:

{% example code/src/Cardinal.WebApp/Background/VehicleLookupWorker.cs lines="24-47" %}

`LookupVehicleAsync` [returns two things](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/builtin-types/value-tuples): a status, and the service's reply if there was one. It doesn't change the quote request, so everything we save is here, in one place.

`UpdateFromVehicleReply` is the extension method we wrote in 0102, and it doesn't need to change.

Two things in `LookupAsync` are easy to get wrong:

- **We create our own [scope](https://learn.microsoft.com/en-us/dotnet/core/extensions/scoped-service).** A [`DbContext`](https://learn.microsoft.com/en-us/ef/core/dbcontext-configuration/) normally lasts as long as one web request. There's no web request here, so there's no scope unless we make one.
- **We catch every exception.** An exception in a controller gives one customer an error page. An exception that escapes from a `BackgroundService` stops the whole application, for everybody.

`LookupVehicleAsync` decides what to do if the lookup fails. For now, we try once, wait five seconds at most, and then give up. In chapter 1 we waited ten, because the customer only got one chance. Now that a failed lookup doesn't lose them, we can give up sooner and let them try again. We'll be coming back to this one, too:

```csharp
private async Task<(VehicleLookupStatus, VehicleReply?)> LookupVehicleAsync(
	QuoteRequest quoteRequest, CancellationToken stoppingToken) {
	try {
		var timeout = TimeSpan.FromSeconds(5);
		return await ActuallyLookupVehicleAsync(quoteRequest.Registration, timeout, stoppingToken);
	} catch (Exception exception) when (!stoppingToken.IsCancellationRequested) {
		logger.LogWarning(
			"Couldn't look up {Registration}: {Message}",
			quoteRequest.Registration,
			exception.Message
		);
		return (VehicleLookupStatus.Failed, null);
	}
}
```

`LookupVehicleAsync` doesn't make the HTTP request itself. That's the job of the last method, `ActuallyLookupVehicleAsync`. We'll use names like this from now on. A method called `ActuallyDoSomething` makes the actual call, once, and doesn't try to deal with anything that goes wrong. `DoSomething` calls it, and decides what to do about failures. When we add retries, only `LookupVehicleAsync` has to change.

This is `GetVehicle` from `HomeController`, moved here and made asynchronous. It used to return null for a registration number that isn't valid. Now it returns a status, because there's more than one reason to have no car:

{% example code/src/Cardinal.WebApp/Background/VehicleLookupWorker.cs lines="75-91" %}

Finally, tell ASP.NET Core to run it:

{% example code/src/Cardinal.WebApp/Program.cs lines="19-21" mark_lines="20" %}

The worker starts with the application, and waits. Nobody's sending it any messages yet.

{: .talk }

In 0102, we said that `async` wouldn't fix the design. So why are we using it here? Think about what each of these lookups would be holding on to while it waited if we used the blocking `Send` instead.

## Step 4: Let the Customer Go

Now `HomeController` doesn't need to call the service. It saves what the customer told us, puts a message in the queue, and sends them to the next page:

{% example code/src/Cardinal.WebApp/Controllers/HomeController.cs lines="1-26" mark_lines="2, 12, 21, 24" %}

The code that called the service has gone, and so has everything it needed: `IHttpClientFactory`, the `VehicleInformationSettings` and three `using` directives.

The order is important. We save first, then send the message. The other way round, the worker could read the message and look for a quote request that isn't in the database yet.

Try it. On the dashboard, set the chance of a delay to 100%, and the shortest and longest delays to 4000 milliseconds. Now look up `AB12CDE`.

The next page appears instantly, but it's nonsense: "We've got your details", with a list of blanks. Wait a few seconds and refresh, and there's the car.

So the first problem is solved, and we've made a new one. We used to have a page that took too long to arrive. Now it arrives before we've got anything to put on it.

## Step 5: A Page for While We're Waiting

The customer needs a page that says what's going on. This one is in `Views/Quote`:

{% example code/src/Cardinal.WebApp/Views/Quote/VehicleLookingUp.cshtml %}

A [`<progress>`](https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/progress) element with no value means "we're busy, but we don't know how long it'll take", which is exactly right. Give it our colours, in `site.scss`:

{% example code/src/Cardinal.WebApp/Styles/site.scss lines="157-161" mark_lines="157-161" %}

In `QuoteController`, the `Vehicle` action chooses a view to suit the status. A second, tiny action returns the status on its own:

{% example code/src/Cardinal.WebApp/Controllers/QuoteController.cs lines="29-50" exclude_lines="35-36" mark_lines="33-34, 37-41, 44-50" %}

A short script asks for that status once a second, and reloads the page when it changes:

{% example code/src/Cardinal.WebApp/wwwroot/js/vehicle-lookup.js %}

If a check fails, the script tries again a second later. The lookup is running on the server, and doesn't care whether anybody's watching. The customer can even close the tab, and come back to the same URL later.

There's one more way in. Somebody could send the email form before we've found the car, and we'd ask for the value of a car with no make or model. The other `Vehicle` action needs to check for that:

{% example code/src/Cardinal.WebApp/Controllers/QuoteController.cs lines="65-74" mark_lines="69-70" %}

Look up the car again, with the same four-second delay. We get an answer straight away, something to look at, and then the car, without touching anything.

{: .talk }

Asking once a second is called polling. If a thousand customers are waiting, that's a thousand requests a second, and nearly all of them get the answer "not yet". When is that good enough? In 0203 we'll use SignalR, so the server can tell the browser when there's news.

{: .talk }

The customer has nothing to do while they wait. What could we ask them for on this page, that doesn't depend on the car?

## Step 6: When It Doesn't Work

There are two ways to not find a car, and the customer needs to do something different for each. If the registration number isn't valid, they need to correct it:

{% example code/src/Cardinal.WebApp/Views/Quote/VehicleNotRecognised.cshtml %}

If the service isn't answering, there's nothing wrong with what they typed, and we've saved it. They only need a button:

{% example code/src/Cardinal.WebApp/Views/Quote/VehicleUnavailable.cshtml %}

Add both views to the `Vehicle` action:

{% example code/src/Cardinal.WebApp/Controllers/QuoteController.cs lines="29-42" mark_lines="35-36" %}

The Try Again button puts another message in the queue, so the controller needs the queue too:

{% example code/src/Cardinal.WebApp/Controllers/QuoteController.cs lines="7, 16-23, 52-63" mark_lines="7, 21-22, 52-63" %}

It only does that if the last lookup failed. If the customer clicks twice, the second click finds that we're already looking, and does nothing.

Set the delay to 8000 milliseconds, and look up a car. After five seconds we get "We can't find your car at the moment", instead of the sad cardinal. Set the delay back to 0%, click Try Again, and there it is.

That's the second problem solved: whatever the service does, we don't lose the customer. But they're the one doing the work of trying again, and we can do that for them.

## Step 7: Try Again, and Be More Patient

If the service didn't answer in five seconds, what should we do differently next time? If it's slow because it's busy, five more seconds probably won't be enough either. So we'll wait twice as long each time: 5 seconds, then 10, then 20.

Put the numbers in `appsettings.json`, where we can change them without changing the code:

{% example code/src/Cardinal.WebApp/appsettings.json lines="12-17" exclude_lines="15" mark_lines="13-14, 16" %}

Add a property for each one to `VehicleInformationSettings`:

{% example code/src/Cardinal.WebApp/Configuration/VehicleInformationSettings.cs lines="4-22" exclude_lines="12-16" mark_lines="9-11, 17-21" %}

The settings file can only hold a number, so `Timeout` turns it into a [`TimeSpan`](https://learn.microsoft.com/en-us/dotnet/api/system.timespan). The code that uses it doesn't need to know that it was in seconds.

Then replace `LookupVehicleAsync` in the worker with one that has a loop:

{% example code/src/Cardinal.WebApp/Background/VehicleLookupWorker.cs lines="49-73" exclude_lines="54, 68-69" %}

There are three ways out:

- We get an answer, so we return it. "That's not a valid registration number" is an answer. Asking again won't change it, so we don't.
- We run out of attempts, so we return `Failed`.
- The application is shutting down. The [`when` clause](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/statements/exception-handling-statements#a-when-exception-filter) doesn't catch that exception, so the loop stops.

Set the delay to 8000 milliseconds again, and look up a car. This time we find it. Cardinal's console shows what happened:

```
Attempt 1 of 3 to look up AB12CDE failed:
  The request was canceled due to the configured HttpClient.Timeout of 5 seconds elapsing.
```

{: .talk }

The service needs eight seconds, but the customer waits for at least thirteen: five for the attempt we abandoned, and eight for the one that worked. And the service did the work twice. Would one attempt with a twenty-second timeout be better? What if the first request had been lost, and was never going to get a reply?

{: .talk }

It's safe to ask this service the same question twice, because asking doesn't change anything. Which of Cardinal's other calls are safe to repeat, and which aren't?

## Step 8: Give It a Chance to Recover

Slow isn't the only way to fail. Set the delay to 0%, and the chance of a 500 Internal Server Error to 100%. Look up a car, and check the time of each attempt.

All three fail in less than half a second. We've used up every chance we had before the service could possibly have recovered. If it's failing because it's overloaded, we've also just tripled the load.

So we'll wait before we try again: one second the first time, then two. Add the setting, and the properties to go with it:

{% example code/src/Cardinal.WebApp/appsettings.json lines="12-17" mark_lines="15" %}

{% example code/src/Cardinal.WebApp/Configuration/VehicleInformationSettings.cs lines="12-17" mark_lines="13-16" %}

And use it in `LookupVehicleAsync`:

{% example code/src/Cardinal.WebApp/Background/VehicleLookupWorker.cs lines="49-73" %}

The new lines are the ones that use `wait`: one reads the setting, and two at the end of the loop wait, then double it. There's no wait after the last attempt, because there's nothing to wait for.

This is called [**exponential backoff**](https://learn.microsoft.com/en-us/dotnet/architecture/microservices/implement-resilient-applications/implement-retries-exponential-backoff). We leave a longer gap after every failure, so a service that's in trouble gets fewer requests from us, not more.

Try it with a 50% chance of a server error, and look up a few cars. Most of them work now, and the customer never finds out that anything went wrong.

The worst case is a service that never replies: 5 + 1 + 10 + 2 + 20 = 38 seconds before we give up. Nobody would look at a frozen page for that long. With a page that tells them what's happening, some of them might.

{: .talk }

If the service goes down while a hundred customers are waiting, all hundred will try again after exactly one second, then all together after exactly two more. Adding a random amount to each wait, called [jitter](https://aws.amazon.com/builders-library/timeouts-retries-and-backoff-with-jitter/), spreads them out. Our service also sends a [`Retry-After`](https://developer.mozilla.org/en-US/docs/Web/HTTP/Reference/Headers/Retry-After) header with its 429 replies, which says how long to wait. How would we use that?

{: .note }

We don't normally write this by hand. [`Microsoft.Extensions.Http.Resilience`](https://learn.microsoft.com/en-us/dotnet/core/resilience/http-resilience) adds retries, backoff, jitter and more to an `HttpClient` in a few lines. We're building our own so we can see what it's doing.

## What We've Lost

The customer isn't kept waiting, we don't lose them, and we don't give up after one failure. All three problems are solved. Now let's restart the server.

Our database is in memory, so a restart normally loses everything. To see what a real system would do, we need a database that survives. We can use a file instead, without changing any code:

```powershell
dotnet run --project src/Cardinal.WebApp -- --ConnectionStrings:Cardinal="Data Source=cardinal.db"
```

1. Set the delay to 8000 milliseconds, and look up a car.
2. While the page says "Finding your car", stop Cardinal with Ctrl+C.
3. Set the delay back to 0%, and start Cardinal again with the same command.
4. Go back to the browser.

It still says "Finding your car", and it always will. The database says we're looking for it. The message that told us to look was in the queue, the queue was in memory, and it's gone. Nobody is looking for this car, and nothing in our system knows that.

The old version was slow, and it failed, but it never did this. When it failed, the customer knew.

This isn't a rare accident. It happens every time we deploy a new version.

When you've finished, delete `cardinal.db` from `src/Cardinal.WebApp`.

{: .talk }

When Cardinal starts, it could look for every request that's still `Pending`, and queue it again. That would work today. What happens when there are two copies of Cardinal running, and we restart one of them?

What we need is a queue that isn't inside our application, so that it's still there when our application isn't. That's the next episode.

## Tests

```powershell
dotnet test
```

The old tests for `HomeController` checked that it had saved the car. It doesn't do that any more, so they've moved to a new class, `VehicleLookupWorkerTests`. What's left for `HomeController` is to check that the customer doesn't wait:

{% example code/tests/Cardinal.WebApp.Tests/Controllers/HomeControllerTests.cs lines="11-28" %}

Background work is harder to test, because the test can't tell when it's finished. Our tests do what the browser does, and keep checking:

{% example code/tests/Cardinal.WebApp.Tests/CardinalApp.cs lines="64-78" %}

The retry tests count how many requests the service received:

{% example code/tests/Cardinal.WebApp.Tests/Background/VehicleLookupWorkerTests.cs lines="58-96" %}

A test that waited five seconds for every timeout would soon get tedious, so `CardinalApp` changes the settings: the first timeout is one second, and there's almost no wait between attempts. That's another good reason to keep those numbers out of the code.

## Exercise: Value the Car in the Background

The next page has the same problem. When the customer enters their email address, the `Vehicle` action calls the Vehicle Valuation Service, and they wait. It only tries once, and if it fails, we lose the email address they've just typed.

Move that call into the background, with retries, and a page to look at while it's happening. The Vehicle Valuation Service has its own failure dashboard, at `http://localhost:5237/failures`. This isn't in the completed code.

### Hints

- Start with the same pieces: a message, a queue, a `BackgroundService` and a status. The new message needs a queue of its own. You could copy `VehicleLookupQueue`, or make it generic.
- Save the email address before you do anything else.
- `EstimatedValue` is null while we're waiting, and also when we've given up, so it can't tell you which. Use a separate status.
- `vehicle-lookup.js` doesn't know anything about cars. It finds the element with the ID `vehicle-lookup`, checks the URL in its `data-status-url`, and waits for a `status` that isn't `Pending`. You can use it as it is.
- If we can't value the car, does the customer have to stop? They probably have a good idea what it's worth. The `Value` page already lets them type in a number, but it'll need different words when there's no estimate.
- One test in `QuoteControllerTests` expects the value to be there as soon as the email address is saved. It'll fail, because that's exactly what you're changing.
- For a bigger challenge: as soon as we've found the car, we know everything the valuation service needs. Could you start the valuation before the customer has typed their email address?

## Next

Our background work goes much better than it did, right up until somebody restarts the server. In the next episode, we'll move the queue out of our application and into RabbitMQ.
