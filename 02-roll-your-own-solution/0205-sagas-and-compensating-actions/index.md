---
title: "0205: Sagas and Compensating Actions"
summary: "We build the payment workflow as a long-running process, including what to do when it goes wrong halfway through."
nav_order: 205
parent: "Chapter 2: Roll Your Own"
has_children: true
body_class: draft
---

# 0205: Sagas and Compensating Actions

We build the payment workflow as a long-running process, including what to do when it goes wrong halfway through.

## What We'll Cover

- The payment flow: create a session, redirect the customer, confirm the payment, activate the policy
- Why this can't be one transaction
- The saga, or process manager: state, messages and correlation
- Timeouts: the customer who never comes back from the payment page
- Compensating actions: refunding the customer when the insurer won't activate the policy
- Saving a saga's state, and handling two messages for the same saga at once

## The Problem

A customer finds a quote they like, and pays for it. Then the insurer has a bad day. We can try it:

1. Get some quotes, and choose Aardvark's.
2. On the payment page, stop. On Aardvark's failure dashboard, `http://localhost:5238/failures`, set the chance of a server error to 100%.
3. Confirm the payment.

Sad cardinal. The customer has paid £207.52, and they're not insured. Our database has no record that they've paid, because we'd have saved that at the end of the action. We can't give them their money back, because we don't know that we've got it.

Here's another. Get some more quotes, go to the payment page, confirm, and close the browser tab before it comes back to Cardinal. The customer has paid, the insurer is fine, and nothing happens at all. Our code only runs when the customer comes back.

{: .talk }

If this happened to you, how would you find out that you weren't insured?

### Why Not One Transaction?

If all this were in one database, we'd put it in a transaction. If any part failed, it would be as if none of it had happened.

But the payment service has its own database, and so does the insurer. We can't lock their rows while a customer looks for their wallet. And once the customer has paid, it *has* happened. We can't roll it back. We can only do something else to make up for it, such as sending the money back. That's called a [**compensating action**](https://learn.microsoft.com/en-us/azure/architecture/patterns/compensating-transaction).

A refund isn't the same as an undo. There's a payment and a refund on the customer's bank statement, and for a while they didn't have their money.

A long-running process, made of steps that each succeed or need to be compensated for, is called a [**saga**](https://microservices.io/patterns/data/saga.html).

{: .note }

The word comes from a [paper from 1987](https://www.cs.cornell.edu/andru/cs711/2002fa/reading/sagas.pdf) by Hector Garcia-Molina and Kenneth Salem, about long transactions in a single database. What we're building is also called a [**process manager**](https://www.enterpriseintegrationpatterns.com/patterns/messaging/ProcessManager.html): one place that remembers how far we've got, and decides what to do next. Most .NET frameworks call it a saga, so we will too.

## Step 1: Draw It First

Before we write any code, we need to know every state that a purchase can be in:

```mermaid
flowchart TD
  Buy[Customer clicks Buy] --> Starting
  Starting -- payment session created --> AwaitingPayment
  AwaitingPayment -- PaymentConfirmed --> Activating
  AwaitingPayment -- PaymentNotMade --> Cancelled
  Activating -- PolicyActivated --> Completed
  Activating -- PolicyActivationFailed --> Refunding
  Refunding -- PaymentRefunded --> Refunded
```

Every arrow is a message, apart from the first two. Every state is either finished, or waiting for somebody. The question to ask about each one is: **what if they never answer?**

The arrows are also our contract, in `Cardinal.Messages`:

{% example code/src/Cardinal.Messages/PurchaseMessages.cs %}

`PurchaseId` is the correlation identifier. It's in every message, so any reply can find its way back to the right purchase.

{: .talk }

`PolicyPaidFor` is an event, but `RefundPayment` is a command. Both of them make somebody do something. Why aren't they the same? The next step has one answer.

## Step 2: Activating the Policy

Each insurer's service already knows how to talk to its insurer, so activation belongs there too. Add a method to the interface:

{% example code/src/Cardinal.Insurers.Common/IInsurer.cs lines="6-13" mark_lines="11-12" %}

The code comes from `PaymentController`. Here's Aardvark's:

{% example code/src/Cardinal.Insurers.Aardvark/AardvarkInsurer.cs lines="2, 18, 26, 78-87, 89-92" mark_lines="2, 18, 26, 78-87, 89-92" %}

Asking for a quote and activating it need the same credentials, so they've moved to a property. `GetQuoteAsync` uses it too. Bullfrog and Capybara are the same idea:

{% example code/src/Cardinal.Insurers.Bullfrog/BullfrogInsurer.cs lines="104-123, 125" mark_lines="104-123, 125" %}

{% example code/src/Cardinal.Insurers.Capybara/CapybaraInsurer.cs lines="15, 23-28, 83-94, 96-107" mark_lines="15, 25, 28, 83-94, 96-107" %}

In `Bullfrog.cs`, use `Token` in the two places that used `authorization`, and delete the variable.

The handler looks familiar:

{% example code/src/Cardinal.Insurers.Common/PolicyPaidForHandler.cs %}

Look at its first line. If this were a command, `ActivatePolicy`, it would have one queue, and all three insurers' services would compete for it. Aardvark's service would pick up Bullfrog's policies. So we announce that a policy's been paid for, and each service checks whether it's one of theirs.

There's no circuit breaker here, on purpose. If a quote fails at once because the circuit's open, the customer has two others. If an activation fails at once, we'd be refunding somebody without even asking the insurer.

{% example code/src/Cardinal.Insurers.Common/InsurerExtensions.cs lines="17-19" mark_lines="19" %}

{: .talk }

Suppose Aardvark activates the policy, but its reply never reaches us. We try again, and that fails too. We publish `PolicyActivationFailed`, and refund the customer. What have we just done? What would you want Aardvark's API to have?

{: .note }

All three of our insurers accept the same payment reference twice. The second time, they send back the same policy. That makes it safe to try again, and it's the most important thing to look for in an API that has anything to do with money.

## Step 3: The Payment Gateway

Something has to ask the payment service whether a customer has paid, and send their money back. That's one more service:

```powershell
dotnet new worker -o src/Cardinal.PaymentGateway
dotnet sln add src/Cardinal.PaymentGateway
dotnet add src/Cardinal.PaymentGateway package Microsoft.Extensions.Http
dotnet add src/Cardinal.PaymentGateway reference src/Cardinal.Messages src/Cardinal.Plumbing
```

Delete `Worker.cs`. This class makes the requests:

{% example code/src/Cardinal.PaymentGateway/PaymentClient.cs %}

A refund has to be safe to repeat. If the first attempt works, but we never hear back, the second gets a [`409 Conflict`](https://developer.mozilla.org/en-US/docs/Web/HTTP/Reference/Status/409), because there's nothing left to refund. So we check why. If it's already been refunded, that's what we wanted.

Two handlers use it:

{% example code/src/Cardinal.PaymentGateway/CheckPaymentHandler.cs %}

{% example code/src/Cardinal.PaymentGateway/RefundPaymentHandler.cs %}

Neither of them catches exceptions, unlike all our other services. There's no `RefundFailed` event, because we wouldn't know what to do with it. We owe the customer money, and giving up isn't an option. If it keeps failing, the message goes to the dead letters, and somebody has to deal with it.

{% example code/src/Cardinal.PaymentGateway/Program.cs %}

{% example code/src/Cardinal.PaymentGateway/appsettings.json %}

{% example code/src/Cardinal.AppHost/AppHost.cs lines="42-44" mark_lines="42-44" %}

## Step 4: The Saga's Memory

A purchase can take half an hour, if the customer can't find their wallet. We'll probably restart the web app in that time, so we need to remember where we've got to:

{% example code/src/Cardinal.WebApp/Data/PurchaseState.cs %}

{% example code/src/Cardinal.WebApp/Data/Purchase.cs %}

{% example code/src/Cardinal.WebApp/Data/CardinalDbContext.cs lines="9" mark_lines="9" %}

It has what we need to carry on from any state, and nothing else. We'll come to `NextCheckAt` and `Version` later.

`PaymentSessionId` and `PaymentReference` have moved here, so delete them from `Quote`. A customer might try twice to buy the same quote, and each attempt has its own payment.

Now the code won't build, because `PaymentController` still uses them. We're about to replace it.

## Step 5: The Saga

Here's the diagram from Step 1, in C#. Create a `Purchases` folder:

{% example code/src/Cardinal.WebApp/Purchases/PurchaseSaga.cs %}

Each method is one arrow, and they all do the same four things: find the purchase, change its state, ask for the next thing to happen, and save. Because of the outbox, the new state and the next message are saved together. Because of the inbox, a repeated message is ignored. That's why we built them first.

`FindAsync` checks that the purchase is in the state we expect. That matters even with an inbox. If we ask about a payment twice, we get two `PaymentConfirmed` messages with different IDs, and both are true. The first one moves the purchase to `Activating`. When the second one arrives, nobody's waiting for it.

This class never talks to an insurer or a payment service. It only makes decisions.

It handles five messages. Register them all, and call that from `Program.cs`:

{% example code/src/Cardinal.WebApp/Purchases/PurchaseSagaExtensions.cs %}

{% example code/src/Cardinal.WebApp/Program.cs lines="7, 29" mark_lines="7, 29" %}

{: .talk }

`PolicyActivated` arrives, and the purchase is already `Refunded`. We log a warning, and ignore it. The customer has a policy and their money. Is a warning enough?

## Step 6: Send the Customer to Pay

`PurchaseController` replaces `PaymentController`:

{% example code/src/Cardinal.WebApp/Controllers/PurchaseController.cs %}

Let's take it one action at a time.

**`Buy`** saves the purchase before it calls the payment service, so whatever happens next, we know that the customer tried. We're still calling an external service while they wait, for once. They can't go to the payment page until we know its address, so there's nothing better to do.

If they click twice, or come back later and click again, they get the same payment page. If they've already paid, they can't pay again. If their last attempt was cancelled or refunded, they get a new one.

**`Return`** is where the payment service sends them, whether they've paid or changed their mind. It doesn't believe the customer. It sends a command, and shows them the progress page. It also doesn't matter if they refresh it.

**`Progress`** and **`State`** are the same idea as "Finding your car".

The web app doesn't check payments any more, so it needs less of the payment service's reply:

{% example code/src/Cardinal.WebApp/Models/PaymentSessionReply.cs mark_lines="3-4" %}

One view covers every state:

{% example code/src/Cardinal.WebApp/Views/Purchase/Progress.cshtml %}

The words matter here. If something goes wrong, the first thing the customer needs to know is that they're not insured, and mustn't drive.

{% example code/src/Cardinal.WebApp/wwwroot/js/purchase.js %}

In `_QuoteList.cshtml`, the button goes somewhere new:

{% example code/src/Cardinal.WebApp/Views/Quote/_QuoteList.cshtml lines="45-48" mark_lines="46" %}

Now we can delete:

- `PaymentController.cs`, and the `Views/Payment` folder
- `AardvarkPolicyReply.cs`, `CapybaraTokenReply.cs`, `CapybaraReply.cs` and `CapybaraPolicy.cs`, from the `Models` folder
- the `Aardvark`, `Bullfrog` and `Capybara` settings from the web app's `appsettings.json`

The web app doesn't know any insurer's password any more.

Run it, and buy a policy. Then try the first problem again: go to Aardvark's payment page, set its server errors to 100%, and confirm. "Setting up your policy", then "You're not insured", and we've refunded your payment. There's an email about it too.

That isn't what the customer wanted. But they know where they stand, and they've got their money.

Now try this. Go to Capybara's payment page, stop `capybara-quotes` on the Aspire dashboard, and confirm. We get "Setting up your policy", and it stays there. Restart the web app if you like. When `capybara-quotes` starts again, it finds the message waiting, and the customer gets their policy.

## Step 7: The Customer Who Never Comes Back

We still have the second problem. If the customer pays and closes the tab, nobody calls `Return`, so nobody asks whether they've paid. The purchase is `AwaitingPayment` for ever.

This is the question we asked about every state: what if they never answer? For a customer, "never" is quite likely. So if we haven't heard, we'll ask:

{% example code/src/Cardinal.WebApp/Purchases/PaymentChecker.cs %}

This is where `NextCheckAt` comes in. It's the same idea as the deadline for quotes: a time, in the database, and a worker that looks for the ones that have passed.

{% example code/src/Cardinal.WebApp/Purchases/PaymentCheckWorker.cs %}

{% example code/src/Cardinal.WebApp/Program.cs lines="30-31" mark_lines="30-31" %}

{% example code/src/Cardinal.WebApp/appsettings.json lines="14-18" mark_lines="16-17" %}

There's a difference, though. When a quote is late, we give up. Here, we don't: we ask again. Giving up would be dangerous. If we decided that a purchase was cancelled, and the payment page was still open, the customer could pay for something we'd forgotten about.

Only the payment service can say that it's too late to pay. It closes a session after thirty minutes, and then the answer to our question is `expired`. Until then, `CheckPaymentHandler` says nothing, and we ask again in a minute.

Try it. Go to the payment page, confirm, and close the tab at once. Within a minute, there's an email in Mailpit with a policy number.

{: .talk }

The payment service can also call *us* when somebody pays. It's called a [webhook](https://docs.stripe.com/webhooks), or a callback. That would be much quicker than asking every minute. Would we still need to ask?

## Step 8: Two at Once

There are now three things that can change a purchase: the customer, the saga and the worker. Any two of them could do it at the same moment.

Suppose that a purchase is `AwaitingPayment`, and two of them read it. One moves it to `Activating`. The other, a moment later, moves it to `Cancelled`. The second one wins, because it saved last, and the customer has paid for a purchase we think was cancelled. That's a **lost update**.

That's what `Version` is for. It has a [`[ConcurrencyCheck]`](https://learn.microsoft.com/en-us/dotnet/api/system.componentmodel.dataannotations.concurrencycheckattribute) attribute, so Entity Framework adds it to every update:

```sql
UPDATE "Purchases" SET "State" = 5, "Version" = 3
WHERE "Id" = '...' AND "Version" = 2
```

If somebody else got there first, the version isn't 2 any more. No rows change, and Entity Framework throws a `DbUpdateConcurrencyException`. This is called [**optimistic concurrency**](https://learn.microsoft.com/en-us/ef/core/saving/concurrency): we don't lock anything, we just make sure that nobody's changed it.

What do we do with the exception? Nothing new:

- In the saga, the message goes back in the queue. Next time, `FindAsync` reads the new state, and makes the right decision.
- In the worker, we try again a second later.
- In `Buy`, we use whatever the other click created.

{: .talk }

In 0204 we had the same kind of problem, and we locked the row, so the second message waited for the first. Here, they both carry on, and one of them fails. Could we have used `FOR UPDATE` here, and `Version` there? When is it better to wait, and when is it better to try again?

## Where We've Got To

At the start of this chapter, one program did everything, in order, while the customer waited. Now there are ten copies of eight programs, and:

- No customer waits for a service that isn't answering, except when we create a payment.
- Any program can stop at any time, and nothing's lost.
- A customer who pays gets a policy, or a refund. If the refund doesn't work, a person finds out.

It took a lot of code that isn't about insurance. And we've left some difficult questions for somebody to answer:

- Who looks at the dead letters, and how do they find out that there are any?
- A purchase has been `Activating` for an hour. How would we know?
- If a customer rings up, how do we find out what happened to them, across eight logs?

{: .talk }

Draw the state diagram for something you work on. Which states are waiting for somebody? What happens if they never answer?

## Tests

```powershell
dotnet test
```

The saga only makes decisions, so its tests are simple. Put a purchase in a state, give it a message, and check where it goes and what it asks for:

{% example code/tests/Cardinal.Tests/Purchases/PurchaseSagaTests.cs lines="41-53, 76-83" %}

This one makes two changes to the same purchase at once:

{% example code/tests/Cardinal.Tests/Purchases/PurchaseSagaTests.cs lines="103-120" %}

And if a refund doesn't work, we must never say that it did:

{% example code/tests/Cardinal.Tests/Services/PaymentGatewayTests.cs lines="61-67" %}

0204 had a test called `Refreshing_the_confirmation_page_sends_the_email_again`. It's gone, because now it doesn't.

## Exercise: You Forgot Something

Some customers go to the payment page and never pay. After thirty minutes, their session expires, and we quietly cancel the purchase. Send them an email instead, with a link to their quotes. This isn't in the completed code.

### Hints

- `PaymentNotMade` means that they cancelled, or that they ran out of time. Those aren't the same. Somebody who clicked Cancel doesn't want an email about it.
- You could add a property to `PaymentNotMade`, or add a new event. Think about what "When Messages Change", in 0202, says about each. What would an old message in the queue look like?
- The saga decides what to do, so that's where the email goes. `SendEmailAsync` already writes the beginning and the end.
- Which state should the purchase be in afterwards? Can the customer still try again?
- The link needs our address. The aggregator gets it from `configuration["PublicUrl"]`.
- One test in `PaymentGatewayTests` says that `expired` and `cancelled` mean the same thing. It'll fail if you add a new event, because that's what you're changing.
- You don't have to wait thirty minutes to test it. Write a test for the saga, and another for `CheckPaymentHandler`, with a session whose status is `expired`.

## Next

A customer rings up. They bought a policy, and something went wrong. The answer is somewhere in the logs of ten programs, mixed up with everybody else's. In the next chapter, we'll follow one customer's messages from one end of Cardinal to the other.
