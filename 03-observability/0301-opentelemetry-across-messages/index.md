---
title: "0301: OpenTelemetry Across Messages"
summary: "We trace a quote request from the browser, through RabbitMQ, to every underwriter and back."
nav_order: 301
parent: "Chapter 3: Observability"
has_children: true
body_class: draft
---

# 0301: OpenTelemetry Across Messages

We trace a quote request from the browser, through RabbitMQ, to every underwriter and back.

## What We'll Cover

- OpenTelemetry: traces, spans, metrics and logs
- The Aspire dashboard for local development
- Propagating trace context through message headers, by hand
- Infrastructure metrics: queue depth, retries, failures
- Business metrics: quotes per minute, response times per underwriter, conversion
- Revenue: running totals of payments and refunds
- Production telemetry with the Grafana stack

## The Problem

A customer rings up. They asked for some quotes at ten past two, and the page took ages. What happened?

Try to find out. Run Cardinal, get some quotes, and open the console logs on the Aspire dashboard. There are ten programs, each with its own log. Every line is about somebody, but it doesn't say who. With one customer, we can work it out from the times. With a hundred, we can't.

In one program, a slow request has a stack trace, or a profiler, or a breakpoint. Here, the work is spread over ten programs, and each of them only knows about its own part.

[**OpenTelemetry**](https://opentelemetry.io/docs/what-is-opentelemetry/) is a standard way for programs to say what they're doing. It has three kinds of data:

- A [**trace**](https://opentelemetry.io/docs/concepts/signals/traces/) is everything that happened because of one request. It's made of [**spans**](https://opentelemetry.io/docs/concepts/signals/traces/#spans). Each span is one piece of work, with a start, an end, and a parent: the piece of work that caused it.
- A [**metric**](https://opentelemetry.io/docs/concepts/signals/metrics/) is a number that we measure over and over again, such as how many messages are waiting.
- A [**log**](https://opentelemetry.io/docs/concepts/signals/logs/) is what it's always been, except that each line can say which trace it belongs to.

It isn't a product, and it doesn't store anything. It's a format, and libraries that write it. Where we send it is up to us, and we'll change our minds about that before the end of the episode.

## Step 1: Turn It On

Every program needs the same setup, so it goes in the plumbing:

```powershell
dotnet add src/Cardinal.Plumbing package OpenTelemetry.Extensions.Hosting
dotnet add src/Cardinal.Plumbing package OpenTelemetry.Exporter.OpenTelemetryProtocol
dotnet add src/Cardinal.Plumbing package OpenTelemetry.Instrumentation.Http
dotnet add src/Cardinal.WebApp package OpenTelemetry.Instrumentation.AspNetCore
```

{% example code/src/Cardinal.Plumbing/TelemetryExtensions.cs %}

.NET [already has classes](https://learn.microsoft.com/en-us/dotnet/core/diagnostics/observability-with-otel) for all of this. `HttpClient` has been creating spans all along, but nobody was listening. `AddSource` and `AddMeter` say which ones we want. Ours will all have names that begin with `Cardinal.`, and we'll get to those soon.

We don't say where to send it, either. Aspire gives every project an environment variable, [`OTEL_EXPORTER_OTLP_ENDPOINT`](https://opentelemetry.io/docs/languages/sdk-configuration/otlp-exporter/), with the address of its own dashboard. That's part of the OpenTelemetry standard, so every exporter understands it.

Each service needs one line. Here's the vehicle service, and it's the same for the valuation service, the email service and the payment gateway:

{% example code/src/Cardinal.VehicleService/Program.cs lines="5-7" mark_lines="6" %}

The three insurers share theirs, in `AddInsurer`:

{% example code/src/Cardinal.Insurers.Common/InsurerExtensions.cs lines="11-13" mark_lines="12" %}

The web app also receives HTTP requests, so it has a bit more:

{% example code/src/Cardinal.WebApp/Program.cs lines="13-15, 17-24" exclude_lines="20, 23" mark_lines="13-15, 18-19, 21-22, 24" %}

Run it, get some quotes, and look at **Traces** on the Aspire dashboard. Every request to the web app is there. So is every call to an insurer. But they're all separate. Click **Get My Quotes**, and that trace has one span: the web app received a form. Then it wrote a row in the outbox, and as far as the trace knows, that was the end of it.

## Step 2: Follow the Message

When one service calls another over HTTP, this works by itself. `HttpClient` adds a header to the request:

```
traceparent: 00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01
```

The long number is the trace. The shorter one is the span that sent the request. The receiver reads them, and starts its own span with that one as its parent. It's a [W3C standard](https://www.w3.org/TR/trace-context/), so it works between programs in any language.

A message can have headers too. We just have to do it ourselves:

{% example code/src/Cardinal.Plumbing/MessageTracing.cs %}

.NET calls a span an [`Activity`](https://learn.microsoft.com/en-us/dotnet/core/diagnostics/distributed-tracing-concepts), because it had them before OpenTelemetry did. `StartActivity` returns null if nobody's listening, which is why there are so many question marks.

If a message arrives with no header, or one that doesn't make sense, we start a new trace. Telemetry should never be the reason that a message fails.

### Sending

{% example code/src/Cardinal.Plumbing/MessageEnvelope.cs mark_lines="1, 10-20, 24-28" %}

`For` starts a span and, a moment later, it's over. All it has to do is exist, so that whatever handles the message has a parent. `Activity.Current?.Id` is the `traceparent`, already in the right format.

{% example code/src/Cardinal.Plumbing/RabbitMqMessageBus.cs lines="20-29" mark_lines="28" %}

### The Outbox

Why put it in the envelope? Why not read `Activity.Current` in `RabbitMqMessageBus`, just before we send?

In the web app, that's too late. The customer's request puts the message in the outbox, and then it's finished. A fifth of a second later, `OutboxDispatcher` sends it. The dispatcher has no idea whose message it is. So the trace has to be saved with the message:

{% example code/src/Cardinal.WebApp/Data/OutboxMessage.cs lines="16-23" mark_lines="19-22" %}

{% example code/src/Cardinal.WebApp/Messaging/OutboxMessageBus.cs lines="18-26" mark_lines="23-24" %}

{% example code/src/Cardinal.WebApp/Messaging/OutboxDispatcher.cs lines="37-47" mark_lines="39-45" %}

{: .note }

`RabbitMQ.Client` can add these headers for us. It has a source of its own, called `RabbitMQ.Client.Publisher`. But it does it at the moment we send, so it has exactly this problem. Everything from the web app would belong to the dispatcher.

### Receiving

{% example code/src/Cardinal.Plumbing/MessageConsumer.cs lines="1, 48-51, 63-73, 75, 84-85, 92-93, 104-110" exclude_lines="108" mark_lines="1, 49-50, 65, 69-73, 85, 93, 105-107, 109" %}

`ReceiveAsync` needs the name of the queue, so we pass it in. While `activity` is the current one, everything that the handler does belongs to it: calls to other services, log messages, and any messages that it sends. The handlers don't have to do anything, and we haven't changed any of them.

If something goes wrong, `RecordFailure` marks the span as an error, and attaches the exception.

### Try It

Get some more quotes, and find the trace for `POST quote/{id:guid}/Cover`. Now it has 27 spans. This is a real one, with a few lines left out:

```
   +0ms webapp:          POST quote/{id:guid}/Cover
  +36ms webapp:            send QuoteRequested
 +146ms aardvark-quotes:     handle QuoteRequested
 +148ms bullfrog-quotes:     handle QuoteRequested
 +151ms capybara-quotes:     handle QuoteRequested
 +216ms aardvark-quotes:       POST
 +217ms bullfrog-quotes:       POST
 +237ms bullfrog-quotes:       GET
 +244ms aardvark-quotes:       send QuoteReceived
 +266ms webapp:                  handle QuoteReceived
+1239ms bullfrog-quotes:       GET
+2241ms bullfrog-quotes:       GET
+3243ms bullfrog-quotes:       GET
+3246ms bullfrog-quotes:       send QuoteReceived
+3284ms webapp:                  handle QuoteReceived
+3322ms webapp:                    send SendEmail
+3543ms email-service:               handle SendEmail
```

We wrote this in 0203, and drew it as a diagram. Now the program draws it for us.

Look at the gap between 36 and 146 milliseconds. Nobody's doing anything. The message is in the outbox, waiting for the dispatcher. And look at Bullfrog, asking once a second whether its quote's ready. If a customer says that Cardinal's slow, we know where to look.

Now break something. On Capybara's failure dashboard, `http://localhost:5240/failures`, set the chance of a server error to 100%, and get some quotes. Both of our attempts to call Capybara are in the trace, in red.

{: .talk }

What did the customer's phone call need? It needed the trace for *their* request. We can filter the traces by `url.path`, and the ID of their quote is in the path. Is that enough? What if they don't know their ID?

{: .talk }

The customer clicked **Get My Quotes**, then **Buy This Policy**, and then came back from the payment page. That's three requests, so it's three traces. Should it be one?

## Step 3: Is the Plumbing Working?

A trace is for one request. To find out about all of them, we need metrics. We'll start with the questions we'd ask if it was three in the morning and somebody had woken us up:

{% example code/src/Cardinal.Plumbing/PlumbingMetrics.cs %}

There are [three kinds](https://learn.microsoft.com/en-us/dotnet/core/diagnostics/metrics-instrumentation#types-of-instruments):

- A **gauge** is what it is right now, such as the number of messages in a queue. It goes up and down.
- A **counter** only goes up. How many there have been isn't very interesting, but how fast it's going up is.
- A **histogram** counts how many values were in each range. That lets us say "95% of messages take less than half a second". An average would hide the slow ones.

The extra values, such as `queue` and `error_type`, are [**tags**](https://learn.microsoft.com/en-us/dotnet/core/diagnostics/metrics-instrumentation#multi-dimensional-metrics). We can use them to split a metric up, or filter it.

{% example code/src/Cardinal.Plumbing/PlumbingExtensions.cs lines="7-13" mark_lines="9" %}

{% example code/src/Cardinal.Plumbing/Retry.cs lines="10-14, 43-45" mark_lines="10-14, 44" %}

The consumer has the rest:

{% example code/src/Cardinal.Plumbing/MessageConsumer.cs lines="13-19, 51-61, 74-80, 105-110" exclude_lines="77" mark_lines="17, 53-57, 60-61, 74, 80, 108" %}

`ExecuteAsync` used to wait for ever. Now it has something to do every five seconds: ask RabbitMQ how long the queue is. `started` goes just after the span that we added in the last step.

Every consumer also measures the dead letters. In 0205, we asked who looks at them, and how they'd find out that there are any. This is half of the answer. The other half is [an alert](https://grafana.com/docs/grafana/latest/alerting/) that goes off when that number isn't zero.

{: .talk }

Every copy of every service measures the dead letters, so we get the same number about twenty times. Is that a waste, or is it a good thing?

Try it. Get some quotes, and go to a payment page. On the payment service's failure dashboard, `http://localhost:5241/failures`, set the chance of a server error to 100%. Then confirm. On the dashboard, under **Metrics**, choose `payment-gateway`. `cardinal.message.handling_time` has a new `error_type`, and about twenty seconds later, `cardinal.queue.depth` for `DeadLetters` goes up to 1.

### The Database

A slow request is often a slow query. Npgsql, which connects us to PostgreSQL, has [spans](https://www.npgsql.org/doc/diagnostics/tracing.html) and [metrics](https://www.npgsql.org/doc/diagnostics/metrics.html) of its own. We only have to ask for them:

{% example code/src/Cardinal.WebApp/Program.cs lines="17-24" mark_lines="20, 23" %}

Run it, wait a minute, and look at **Traces**. They're all called `postgresql`, and we haven't done anything yet. `OutboxDispatcher` looks in the outbox five times a second, and two more workers look for something to do every second. None of that is part of a request, so each query starts a trace of its own. We counted 59 in 15 seconds, with nobody using the site.

So we only record a query if something else is already being traced:

{% example code/src/Cardinal.WebApp/Program.cs lines="1, 45-52" mark_lines="1, 47-51" %}

`Activity.Current` is null in a worker, because nobody asked it to do anything. In a controller or a message handler, it's the request or the message.

Get some quotes, and look at the trace for `POST quote/{id:guid}/Cover` again. We had 75 spans, and 48 of them were queries. Click on one to see its SQL. Where there should be a value, it says `@p`, so a customer's name doesn't get into our traces that way.

Under **Metrics**, `webapp` has `db.client.operation.duration`, which is how long the queries take, and `db.client.connection.count`, which is how many connections we're using.

{: .note }

This is only our side of the conversation. PostgreSQL and RabbitMQ know plenty about themselves, such as how much memory they're using, but they don't send it to us. Something else has to go and ask them. In production, that's one of the jobs of the Collector, which we'll come to in Step 6.

{: .talk }

If a worker's query gets slow, there's no trace to tell us. Where would we notice? And does one customer really need 48 queries?

## Step 4: Is the Business Working?

Suppose that every queue's empty, nothing's failing, and every server's healthy. And nobody's bought a policy since Tuesday. Those metrics would all be green.

So we need some more, that a person who's never heard of RabbitMQ would care about. In the web app, create a `Telemetry` folder:

{% example code/src/Cardinal.WebApp/Telemetry/BusinessMetrics.cs %}

{% example code/src/Cardinal.WebApp/Program.cs lines="10, 25" mark_lines="10, 25" %}

There's one line for each, wherever the thing happens. In `QuoteController`, when a customer asks for quotes:

{% example code/src/Cardinal.WebApp/Controllers/QuoteController.cs lines="5, 12-17, 208-213" mark_lines="5, 15-16, 210" %}

In `QuoteAggregator`, when an insurer answers:

{% example code/src/Cardinal.WebApp/Quotes/QuoteAggregator.cs lines="5, 11-16, 41-44" mark_lines="5, 11-16, 44" %}

That's not how long the insurer's API took. It's the time from the customer's click until we have an answer, including the outbox, the queue, our retries and Bullfrog's polling. If we're the slow ones, it's in there.

And in `PurchaseSaga`, when money moves:

{% example code/src/Cardinal.WebApp/Purchases/PurchaseSaga.cs lines="5, 15-20, 43-44, 75-76, 100-101" mark_lines="5, 15-20, 44, 76, 101" %}

Conversion isn't here, because it isn't something that we measure. It's policies sold, divided by quotes requested. We can work it out later, from two things that we did measure.

We don't count revenue as payments minus refunds, either. Two numbers tell us more than one. If £10,000 comes in and £9,000 goes back, that's not a quiet day. It's a very bad one.

{: .warning }

These aren't the accounts. They start again from zero when the web app does. If it stops at the wrong moment, a payment might not be counted. If saving fails after we've counted it, the message comes back, and we count it twice. When somebody wants to know how much money we've made, ask the database.

{: .talk }

Who should be woken up at three in the morning if conversion halves? Is it the same person as for the dead letters?

## Step 5: What Not to Record

### Personal Data

Look at what the consumer has been logging since 0202:

```csharp
logger.LogInformation("Received {Message}", message);
```

`QuoteRequested` has the driver's name and date of birth in it. `SendEmail` has the whole email. When that went to a console on our own computer, it didn't matter much. We're about to send our logs to a place where a lot of people can search them, and they might be there for years.

{% example code/src/Cardinal.Plumbing/MessageConsumer.cs lines="76-78" mark_lines="77" %}

The log line doesn't need to say which message it was any more. It has a trace ID.

{: .talk }

We still record a car's registration number: it's in the URL when we look it up, and `Retry` logs it. Is that personal data?

### Too Many Tags

It's tempting to add the quote ID to a metric, so that we can find it. Don't. Every different value of a tag is a separate series of numbers, which somebody has to store. Three insurers and four kinds of answer make twelve. A million quotes make a million. This is called [**cardinality**](https://prometheus.io/docs/practices/instrumentation/#do-not-overuse-labels), and it's how people get surprising bills.

IDs go in traces and logs. Tags are for things that we could write a list of.

### Noise

Entity Framework logs every query, and the dispatcher looks in the outbox five times a second. That's 432,000 lines a day that say nothing happened:

{% example code/src/Cardinal.WebApp/appsettings.json lines="2-8" mark_lines="5-6" %}

## Step 6: Somewhere to Keep It

The Aspire dashboard is for development. It keeps everything in memory, and forgets it when we stop. In production, we need something that remembers, that can draw charts, and that can wake us up.

There are lots of choices, and they nearly all understand OpenTelemetry. We'll use Grafana's, because we can run it here. It's really four programs: [**Tempo**](https://grafana.com/docs/tempo/latest/) stores traces, [**Prometheus**](https://prometheus.io/docs/introduction/overview/) stores metrics, [**Loki**](https://grafana.com/docs/loki/latest/) stores logs, and [**Grafana**](https://grafana.com/docs/grafana/latest/) shows them to us. Grafana has [an image with all of them in it](https://grafana.com/docs/opentelemetry/docker-lgtm/), for development.

In the AppHost, every project now needs one more setting, and we've already got eight copies of the same three lines. So first, tidy up:

{% example code/src/Cardinal.AppHost/AppHost.cs lines="1-4, 19-35, 44-72" mark_lines="1-2, 22, 24, 27-30, 44-59, 62-63, 65-72" %}

{% example code/src/Cardinal.AppHost/appsettings.json lines="1-3" mark_lines="2" %}

`grafana/cardinal.json` is a dashboard. It's a long file, and nobody writes them by hand: draw one in Grafana, and export it. Get ours from the completed code, and put it in a `grafana` folder in `Cardinal.AppHost`.

Look at what *hasn't* changed. There's nothing in any of our services. We've swapped one kind of telemetry storage for another by changing an environment variable.

Change `Grafana` to `true`, and run it. It's a big image, so the first time takes a while. Get some quotes and buy a policy, or two. Then go to `http://localhost:3000`.

The numbers at the top are for the business, and the dead letters. Below that are how often customers ask for quotes, how long each insurer takes, how many messages are waiting, and what's failing. The charts that show a rate need at least two of something before they have anything to draw.

To find a trace, go to **Explore**, and choose **Tempo**. [This finds every trace](https://grafana.com/docs/tempo/latest/traceql/) for one customer's quotes, if we replace `ID` with the ID from their address bar:

```
{ span.url.path =~ ".*ID.*" }
```

Open one, and each span has a link to its logs.

{: .note }

In production, programs don't usually send their telemetry straight to where it's stored. They send it to an [OpenTelemetry Collector](https://opentelemetry.io/docs/collector/), which passes it on. That's where to put passwords, remove personal data that got through, and decide how much to keep.

{: .talk }

We're keeping every trace. With a thousand customers a minute, that's a lot of traces that say everything was fine. Which ones would you throw away? When would you know?

## Where We've Got To

- One customer's request is one trace, through every queue and every service.
- We can see how long everything takes, including the time when nobody's doing anything.
- We know when there's something in the dead letters.
- We know whether we're selling any insurance.

Getting a trace through a queue took a class of its own, a column in the outbox, and changes to the envelope, the sender and the consumer. Most messaging frameworks do that for us. Now we know what they're doing.

## Tests

```powershell
dotnet test
```

Two copies of the trace have to survive: the one in RabbitMQ, and the one in the outbox. This test makes the handler fail once, to check that the second attempt is still in the same trace:

{% example code/tests/Cardinal.Tests/Plumbing/MessagingTests.cs lines="85-95" %}

Metrics are just as easy to break as anything else, and nobody notices until they need them. [`MetricCollector`](https://learn.microsoft.com/en-us/dotnet/api/microsoft.extensions.diagnostics.metrics.testing.metriccollector-1) is in `Microsoft.Extensions.Diagnostics.Testing`:

{% example code/tests/Cardinal.Tests/BusinessMetricsTests.cs lines="25-39" %}

## Exercise: Stuck Purchases

In 0205, we asked how we'd know if a purchase had been `Activating` for an hour. We still don't. Add a metric for the age of the oldest purchase in each state that's waiting for somebody else: `Activating` and `Refunding`. This isn't in the completed code.

### Hints

- Is it a gauge, a counter or a histogram?
- A purchase doesn't know when it got to its current state. `MoveTo` is the only place that changes it.
- `PaymentCheckWorker` already looks at the purchases once a second. `PaymentChecker` is a good place to do the measuring.
- What should the metric say when there aren't any? If we stop recording it, a gauge keeps its last value, so somebody could be woken up for a purchase that was fixed an hour ago.
- `AwaitingPayment` isn't on the list. Why not?
- To test it, save a purchase that's been `Activating` for an hour, and use a `MetricCollector`, like `BusinessMetricsTests`.
- To try it, stop `capybara-quotes` on the Aspire dashboard, and buy one of Capybara's quotes.

## Next

We've written a lot of plumbing. In the next chapter, we'll find out how much of it somebody else has already written for us.
