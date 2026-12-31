# Split Chapter 4 Into Six Modules

## Context

0401 rewrites every service in one go. The solution doesn't build from Step 1 until Step 5, and the page itself says that
a real system would move one message at a time. 0402 then covers deadlines, two sagas, ServicePulse and licensing.
Each page is about 4,000 words.

Dylan has chosen to migrate **one conversation at a time**, and to separate sagas from operations. Cardinal must build,
pass its tests and work at the end of every module, with both messaging systems running side by side until 0404.

## The Modules

Titles are suggestions.

| Module | What moves | New ideas | Code at the end |
|---|---|---|---|
| **0401: A First NServiceBus Endpoint** | `SendEmail` | Endpoint, command, handler, routing, recoverability, error queue, the bridge | **New** |
| **0402: Events and the Outbox** | Cars: `LookupVehicle`, `VehicleFound`, `VehicleValued` and their failures | Publish/subscribe, `IsLastTry`, `SameTraceBehavior`, NServiceBus's outbox, the transactional session written out | **New** |
| **0403: Scatter-Gather with NServiceBus** | Quotes: `QuoteRequested`, its answers, `QuotesChanged` | Delayed messages, `[RequiresTransactionalSession]`, circuit breaker or rate limiting | **New** |
| **0404: Deleting the Plumbing** | Purchases: payments, policies, refunds | `IMessageSession`, the deletion, before and after, what it costs | Today's 0401 |
| **0405: NServiceBus Sagas** | Nothing: today's 0402, Steps 1 to 4 | Deadlines, both sagas, replies, late policies | **New**: today's 0402 without ServicePulse and rate limiting |
| **0406: NServiceBus in Production** | Nothing: today's 0402, Steps 5 and 6 | ServicePulse, retrying safely, rate limiting for email, licensing | Today's 0402 |

Two of the six snapshots already exist and are tested, so the new ones have a fixed place to arrive at.

## How the Two Systems Live Together

- **Shared message types.** 0401 deletes our `ICommand` and `IEvent`, and uses `NServiceBus.MessageInterfaces`
  everywhere. `IMessageBus` keeps working, constrained to NServiceBus's interfaces.
- **One RabbitMQ.** Our queues are named after messages, NServiceBus's after endpoints. `error` and `DeadLetters` are
  both there until 0404. `Cardinal.Plumbing` keeps `RabbitMQ.Client` 7.3.1, which `NServiceBus.RabbitMQ` 11.2.2 accepts.
- **The bridge is our outbox.** Code that hasn't moved (`QuoteAggregator`, `PurchaseSaga`, `RetrieveController`) still
  saves `SendEmail` through `OutboxMessageBus`. `OutboxDispatcher` sends that one type with `IMessageSession`, using the
  outbox's `MessageId` as NServiceBus's message ID and carrying on the saved trace. It never needs a second type, and it
  goes in 0404.
- **A program can use both.** In 0403, the insurers' services handle `QuoteRequested` with NServiceBus and
  `PolicyPaidFor` with our consumer. Each message type belongs to one system, never both.

## Code, Module by Module

Take each file from today's 0401 wherever it can be used unchanged.

1. **0401**, from 0301:
   - Set up both endpoints in `Program.cs`, as simply as possible, with the default retries (changed after review:
     `EndpointExtensions` arrives in 0402). Add the RabbitMQ management URL in the
     AppHost, and NServiceBus's sources and meters in `TelemetryExtensions`.
   - Convert `Cardinal.EmailService`. The web app becomes a **send-only** endpoint, so it needs no persistence yet.
   - Add the bridge to `OutboxDispatcher`.
2. **0402**:
   - Convert the vehicle and valuation services. Add `RetryExtensions`, `SameTraceBehavior` and the 4-second timeout.
   - The web app becomes a full endpoint: `DatabaseExtensions`, SQL persistence, outbox. Convert `VehicleHandler` and
     `ValuationHandler`. `HomeController.Index` and `QuoteController.Lookup` open their own sessions.
   - Our outbox and inbox stay, for the conversations that haven't moved.
3. **0403**:
   - Convert `QuoteRequestedHandler`, `QuoteHandler`, `QuoteAggregator` and `QuotesChangedHandler`. Set the circuit
     breaker's limit to 9.
   - Add `StopWaitingForQuotes`, `Deadline`, `LockRequestAsync` and the attribute. Use the attribute on `Cover` and in
     `RetrieveController`. Delete `QuoteDeadlineWorker`.
4. **0404**: `git mv` today's 0401. Its code shouldn't change.
5. **0405**: copy today's 0402. Take out `PlatformExtensions`, the two ServicePlatform packages, the AppHost's
   ServicePulse code and setting, and `OnConsecutiveFailures`.
6. **0406**: `git mv` today's 0402. Its code shouldn't change.

Each snapshot keeps the tests for whatever plumbing it still has. `EndpointTests` arrives in 0401 and grows with each
module, and 0401 to 0403 need both `FakeMessageBus` styles where both systems are in use.

### Check These Early

- That a send-only endpoint accepts the shared recoverability settings.
- That a bridged email is part of the right trace, and that sending it twice keeps the same message ID.
- That the web app's old handlers, with our `Inbox` transaction, work with the `CardinalDbContext` from `AddDatabase`.
- In 0403, `HttpClient`'s 4-second timeout also limits `PolicyPaidFor`, whose `Retry` allows longer. Give the quotes a
  timeout of their own if it does.

## Pages

- Do 0404 and 0406 first as renames, then write the others around them. Move existing prose rather than rewriting it.
- 0401 opens with the sponsorship note and today's "The Problem", then explains why we move one conversation at a time.
  Its demo is to stop Mailpit and find the message in `error`.
- Add a `{: .talk }` to 0401 about messages still in the old queue on the day you switch, which Aspire's empty RabbitMQ hides.
- 0401 to 0403 each end with a small table: which conversations have moved, and lines of C#. It goes **up** before it
  goes down, and the pages should say so. The full comparison and "What It Costs" stay in 0404.
- Exercises: "Use the Attribute Everywhere" moves to 0403. "Send It to the Right Insurer" stays in 0404. "The Refund
  That Never Happens" goes in 0405, with its hint about ServicePulse reworded.
- Scripts are only outlines. Give each module a matching outline, and write no script prose.

Also update:

- `04-nservicebus/index.md`, and `OVERVIEW.md` (20 episodes, and the Chapter 4 list). Leave `PROPOSAL.md` alone.
- References to 0401 and 0402 in 0301's and 0501's scripts, `external-services/traffic-simulator.md` (its 0402 results
  become 0406) and every Chapter 4 page.
- `.claude/skills/nservicebus`: episode numbers, line counts, and "convert everything in one go", which is now wrong.
- Copy this plan to `.claude/plans/split-chapter-4.md`. Old plans keep their old numbers.

Chapters 5 and 6 aren't affected: they start from Chapter 3's code. The addresses of both existing pages change, so any
links that reviewers have will stop working.

## Verification

1. `dotnet build` and `dotnet test` in all six `code/` folders.
2. `git diff -M` shows that 0404's and 0406's code only moved.
3. Diff each snapshot against the next: only that module's conversation should change.
4. Follow 0401 to 0403 step by step in a scratch copy, building after every step.
5. Run 0401 to 0405 under Aspire with the Traffic Simulator: quotes, a purchase, a refund, and every email exactly once.
   Then break the module's own service and check what the customer sees.
6. In 0401, stop the web app between saving and sending, and check that the email still goes.
7. Run 0406's ServicePulse retry demo once.
8. `bundle exec jekyll build`, and check the starting and completed downloads for each module.
9. After Dylan has reviewed and pushed, use `sync-board` for the four new cards and two renamed ones.
