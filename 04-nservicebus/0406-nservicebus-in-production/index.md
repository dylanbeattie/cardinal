---
title: "0406: NServiceBus in Production"
summary: "What to do about the error queue, and the tools for running NServiceBus in production."
nav_order: 406
parent: "Chapter 4: NServiceBus"
has_children: true
body_class: draft
---

# 0406: NServiceBus in Production

What to do about the error queue, and the tools for running NServiceBus in production.

## What We'll Cover

- ServiceControl and ServicePulse
- Retrying a failed message, and when it's safe
- Rate limiting, for when the mail server's down
- Which tool to look at: Aspire, Grafana or ServicePulse
- Licensing, pricing and support

## The Problem

There's a problem that we've been putting off since 0204. When a message goes to the error queue, who looks at it? What do they do next? So far, the answer has been RabbitMQ's management page, and a lot of patience.

It matters more than it did. Since 0405, our handlers don't catch anything, so every message that fails three times ends up there.

{: .note }

Particular Software sponsors this series. There's more about what that means at the start of [0401](../0401-a-first-nservicebus-endpoint/).

## Step 1: What's in the Error Queue?

Particular's other tools are separate programs:

- [**ServiceControl**](https://docs.particular.net/servicecontrol/) reads the error queue, and keeps what it finds in a database. It also collects a copy of every message that worked, and measurements from every endpoint.
- [**ServicePulse**](https://docs.particular.net/servicepulse/) is a web page that shows us all of it.

There's [an Aspire package](https://docs.particular.net/platform/aspire) for the programs, and [an NServiceBus package](https://docs.particular.net/platform/connecting) that connects our endpoints to them:

```powershell
dotnet add src/Cardinal.AppHost package Particular.Aspire.Hosting.ServicePlatform
dotnet add src/Cardinal.Plumbing package NServiceBus.ServicePlatform.Connector
```

{% example code/src/Cardinal.Plumbing/PlatformExtensions.cs %}

{% example code/src/Cardinal.Plumbing/EndpointExtensions.cs lines="33-43" mark_lines="38" %}

- [**Heartbeats**](https://docs.particular.net/monitoring/heartbeats/) say that an endpoint is still running.
- [**Message audit**](https://docs.particular.net/nservicebus/operations/auditing) sends a copy of every message that we handle.
- [**Saga audit**](https://docs.particular.net/nservicebus/sagas/saga-audit) sends a copy of a saga's data each time it changes.
- [**Metrics**](https://docs.particular.net/monitoring/metrics/) are the length of each queue, and how long everything takes.

{: .warning }

A copy of every message means a copy of every customer's name and date of birth, in another database. In 0301, we stopped writing those to our logs. Before you turn on auditing in production, decide how long to keep the copies, and who can read them. NServiceBus can also [encrypt parts of a message](https://docs.particular.net/nservicebus/security/property-encryption).

That's five more containers, so it's off unless we ask for it, like Grafana:

{% example code/src/Cardinal.AppHost/AppHost.cs lines="22-28, 44-68, 82-90" mark_lines="25, 62-66, 83-90" %}

Change `ServicePulse` to `true` in the AppHost's `appsettings.json`:

{% example code/src/Cardinal.AppHost/appsettings.json mark_lines="3" %}

The first time, there's a lot to download. When it's running, open **particular-servicepulse** from the Aspire dashboard. Under **Monitoring**, there's a line for each of our eight endpoints.

Now lose a message. Get some quotes, set Aardvark's server errors to 100% on `http://localhost:5238/failures`, and buy its policy. In ServicePulse, look at [**Failed Messages**](https://docs.particular.net/servicepulse/intro-failed-messages):

- There's one `PolicyPaidFor`, from `Cardinal.Insurers.Aardvark`.
- Click on it, and there's the exception, the stack trace, the headers, and what was in the message.
- There's a button to retry it.

Fix Aardvark, but don't click the button yet. Wait until the customer has had their refund. *Now* retry it. The message goes back to Aardvark's queue, and it works: it's gone from the list. But there's no policy. `aardvark-quotes` has logged that it was too late, which is what `ActivateBefore` is for.

{: .important }

A retry button is only safe if every handler can cope with a message from an hour ago. Nobody who's retrying a hundred messages at three in the morning is going to read our code first.

{: .talk }

Which of Cardinal's messages would you be happy to retry the next day? `RefundPayment`? `QuoteRequested`? `SendEmail`?

## Step 2: When the Mail Server's Down

A retry button is useful for one message. It's not much fun for a thousand. If the mail server stops for ten minutes, every email gets its three tries, fails, and goes to the error queue. Nothing was wrong with any of them.

In 0403, we decided that NServiceBus's rate limiting wasn't right for quotes, because there's somebody waiting. Nobody's watching a page for an email. It can be a few minutes late, as long as it gets there:

{% example code/src/Cardinal.EmailService/Program.cs mark_lines="5-8" %}

After five failures in a row, this endpoint handles one message at a time, and waits five seconds after each failure. The rest stay in the queue. As soon as one email goes, it's back to full speed.

Every email gets three tries. If the limit was three or less, one bad address could slow down everybody else's email.

We tried it with an email every second, and a mail server that was switched off for 40 seconds. Without rate limiting, 25 of the 40 emails went to the error queue. With it, none did, and they'd all arrived within ten seconds of the mail server coming back.

To see it work, break the email service as we did in 0401: change `Mail:Port` to 1026 in its `appsettings.json` while it's running, and get quotes for a few customers. `email-service` logs that a circuit breaker is "in the armed state". Change it back to 1025, and it's "disarmed".

{: .note }

This doesn't give an email any more tries. It only uses them up more slowly. If the mail server's down for an hour, some emails will still go to the error queue.

{: .talk }

We could turn this on for every endpoint. What would it do to the insurers' services? They hear about every policy that's sold, and ignore the ones that aren't theirs. NServiceBus counts that as a success. What does that do to the number of failures in a row?

## Step 3: Which Tool Do We Look At?

We've got the Aspire dashboard, Grafana, and now ServicePulse. They overlap, but they answer different questions:

| Question | Where to look |
|---|---|
| Is it working, and how fast? | Grafana, or ServicePulse |
| How many policies have we sold? | Grafana. NServiceBus doesn't know what a policy is |
| What happened to this customer's request? | A trace, in Grafana or the Aspire dashboard |
| Which messages failed, and can we try them again? | ServicePulse |

NServiceBus's telemetry is ordinary OpenTelemetry. We didn't change anything for this episode, and both sagas are in our traces already. We could leave ServicePulse out altogether and still see what's going on. We couldn't retry anything.

0404's dashboard counts the messages that have gone to the error queue. ServicePulse shows us the ones that are still there, and what's in them.

## Licensing, Pricing and Support

We said in 0404 that NServiceBus costs money. This is what to find out before you decide:

- **What we pay for.** Look at [Particular's pricing page](https://particular.net/pricing), and work it out for your own system. It depends on how many endpoints you have, and how many messages they handle in a day. We have eight endpoints. In 0403, making each insurer a separate endpoint was a technical decision. It might also be a financial one.
- **What happens if we stop paying.** NServiceBus logs an error when it starts, and carries on handling messages. Read the licence to find out what you're allowed to do.
- **Development is free**, with a licence from [Particular's website](https://particular.net/license/nservicebus). Without one, there's a trial, and then a red banner in ServicePulse. Don't commit a licence to a public repository.
- **What we get.** Somebody to ring. When our own consumer stopped at two in the morning, that was us. That's hard to put a price on until you've needed it.

{: .talk }

Work out what your own plumbing costs. How many days did it take to write? How many days a year does it take to look after? Who understands it, and what happens when they leave?

## Where We've Got To

| Lines of C# in `src` | 0301 | 0404 | 0405 | 0406 |
|---|---|---|---|---|
| `Cardinal.Plumbing` | 612 | 172 | 87 | 106 |
| `Cardinal.WebApp` | 1,629 | 1,542 | 1,630 | 1,630 |
| Everything | 3,244 | 2,670 | 2,639 | 2,678 |

This episode only added 39 lines. Nearly all of it is configuration, and none of it is in a handler or a saga.

Chapter 2 wasn't a waste of time. Nothing in this chapter is a new idea. An endpoint has a consumer, recoverability is a retry, the error queue is a dead letter queue, and a saga is a row with a state in it. When something goes wrong at two in the morning, it helps to know what's underneath.

## Next

[0501: Messaging with MassTransit](../../05-masstransit/0501-messaging-with-masstransit/). We go back to the code from the end of Chapter 3, and do all of this again with a different library.
