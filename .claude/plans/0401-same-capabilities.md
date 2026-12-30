# 0401: Same Capabilities, on NServiceBus

## Context

0401 should be the smallest set of changes that moves 0301's capabilities from our plumbing to NServiceBus. Today it
also changes what the application does: the four `...Failed` events are gone, and deadlines replace them. This plan
takes the business changes out of 0401. External reviewers are waiting, so it also avoids changing 0402's code.

## What's in 0401 Now

### Framework and infrastructure (stays, unless noted)

- `ICommand`/`IEvent`, `IMessageBus`, `IMessageHandler`, `MessageConsumer`, `Topology` and so on become NServiceBus.
- One queue per endpoint, not per message type. Commands are routed in `Program.cs`. Handlers are found by scanning.
- `Retry` becomes recoverability: 3 tries for everybody, 1s then 2s apart. The whole handler runs again, not just the
  call. In 0301 the quote service had 2 tries, 1s apart; the others had 3.
- Timeouts are fixed (4s, 5s or 8s), where `Retry` doubled them (5s, 10s, 20s; for quotes, 8s then 16s).
- `DeadLetters` becomes `error`. The circuit breaker is gone. **Put it back.**
- Our outbox and inbox become NServiceBus's, plus a transactional session for controllers (about 1s slower).
- `Cover` locks the request, because a failed insert would now end the whole transaction.
- `PaymentChecker` sends with `IMessageSession`, outside the outbox.
- `QuoteDeadlineWorker` becomes a delayed message, `StopWaitingForQuotes`. The rule is the same: 30 seconds.
- Tracing, metrics and two Grafana panels use NServiceBus's telemetry.
- Quotes come back with `Reply` (`IMessage`), not `Publish` (`IEvent`). **Not needed for the switch: revert.**

### Business behaviour (comes out)

- Removed: `VehicleLookupFailed`, `VehicleValuationFailed`, `QuoteFailed`, `PolicyActivationFailed`.
- New: a 15s deadline for finding the car, and another for valuing it.
- New: a 45s deadline for activating a policy, then a refund. 0301 refunds when the insurer's last try fails.
- New: `PolicyPaidFor.ActivateBefore`. Insurers' services ignore a policy after 30s.
- Changed: an insurer that fails holds up the round until the 30s deadline. In 0301, the round could finish early.
- Changed: `QuoteStatus.Failed` is gone, so the page, the email and the response-time metric can't tell "failed" from
  "never answered". The email counts missing insurers (`NeverAnswered`) and doesn't name the ones that failed.

## Changes to 0401's Code

1. **Messages**: restore the four `...Failed` events. Remove `ActivateBefore`. `QuoteReceived` and `QuoteDeclined` are
   `IEvent` again.
2. **Plumbing**: a small `IMessageHandlerContext` extension, `IsLastTry`, which compares `Headers.DelayedRetries` with
   the number of retries set in `EndpointExtensions` (one shared constant). It's false during shutdown.
3. **Handlers** (`LookupVehicleHandler`, `VehicleFoundHandler`, `QuoteRequestedHandler`, `PolicyPaidForHandler`): put
   0301's `catch` back around the external call, as `catch (Exception) when (context.IsLastTry)`, and publish the
   `...Failed` event. Earlier tries throw, and NServiceBus retries. As in 0301, a reported failure is handled, so it
   doesn't go to the error queue. Refunds, emails and unexpected errors still do.
4. **Web app**: restore 0301's `VehicleHandler`, `ValuationHandler`, `QuoteHandler`, `PurchaseSaga`, `QuoteStatus`,
   `_QuoteList.cshtml` and email text, changing only the NServiceBus parts. Remove `NeverAnswered`, the vehicle,
   valuation and policy deadlines, and their settings. Keep `StopWaitingForQuotes`, `Deadline` and `LockRequestAsync`.
5. **Circuit breaker**: keep 0301's `CircuitBreaker` and its tests, around `insurer.GetQuoteAsync` only (not activation,
   as 0205 explains). An open circuit publishes `QuoteFailed` at once, without a retry:
   `catch (Exception e) when (e is CircuitOpenException || context.IsLastTry)`. It now counts every try, not every
   message, so `Failures` goes from 3 to 9: still three customers in a row.
6. **Tests**: port 0301's failure tests back. Add tests for `IsLastTry`: an early try throws, the last one publishes.

## 0402

The circuit breaker needs a decision there, because 0402 has no `QuoteFailed` to publish: leave it out, and say why.
Otherwise its code doesn't change. The deadlines, `ActivateBefore`, `Reply` and the removal of the `...Failed` events are
introduced there, where the sagas and the ServicePulse retry demo need them.

## Pages and Notes

- `0401/index.md`: rewrite the parts about failure and deadlines (Steps 1, 3, 4 and 6), the circuit breaker (Step 5
  and What It Costs), the line counts, and every
  `lines`/`mark_lines` that moves.
- `0402/index.md`: explain the deadlines and the end of `...Failed` as new, then fix marks, references to 0401 and the
  line counts.
- `.claude/skills/nservicebus` (`SKILL.md` and references): the "failures from deadlines" decision now starts in 0402.
- Copy this plan to `.claude/plans/0401-same-capabilities.md`. Run `sync-board` if "What We'll Cover" changes.
- Video scripts: leave alone.

## Verification

- `dotnet build` and `dotnet test` in 0401 and 0402, then `bundle exec jekyll build`.
- Diff 0301 against 0401: every remaining change should be in the infrastructure list above.
- Run 0401 under Aspire: a normal purchase; Aardvark at 100% errors (named in the email, and the round finishes early);
  a vehicle lookup that fails; a failed activation (refunded after the last try); a customer who closes the tab.
- Run 0402's ServicePulse retry demo once.
