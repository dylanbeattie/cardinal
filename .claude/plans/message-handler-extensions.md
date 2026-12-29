# Move message handler registration out of Program.cs

## Context

By 0205, the web app's `Program.cs` has 14 `AddMessageHandler<TMessage, THandler>()` lines, and 13 of them repeat one of
four handler classes. Dylan wants one call per handler, such as `builder.Services.AddVehicleMessageHandlers()`.

C# only allows extension blocks in top-level, non-generic static classes, so they can't go inside the handler. Dylan
chose a separate static class **in its own file**, next to each handler. There's no reflection, and no change to
`Cardinal.Plumbing`.

## The pattern

`Handlers/VehicleHandlerExtensions.cs`, using the existing `AddMessageHandler` in
`Cardinal.Plumbing/PlumbingExtensions.cs`:

```csharp
using Cardinal.Messages;
using Cardinal.Plumbing;

namespace Cardinal.WebApp.Handlers;

public static class VehicleHandlerExtensions {
	extension(IServiceCollection services) {
		public IServiceCollection AddVehicleMessageHandlers()
			=> services
				.AddMessageHandler<VehicleFound, VehicleHandler>()
				.AddMessageHandler<VehicleNotRecognised, VehicleHandler>()
				.AddMessageHandler<VehicleLookupFailed, VehicleHandler>();
	}
}
```

| New file in `Cardinal.WebApp` | Method | Added in |
|---|---|---|
| `Handlers/VehicleHandlerExtensions.cs` | `AddVehicleMessageHandlers` | 0202 |
| `Handlers/ValuationHandlerExtensions.cs` | `AddValuationMessageHandlers` | 0202 |
| `Handlers/QuoteHandlerExtensions.cs` | `AddQuoteMessageHandlers` | 0203 |
| `Purchases/PurchaseSagaExtensions.cs` | `AddPurchaseMessageHandlers` | 0205 |

Handlers with one message keep their `AddMessageHandler` line: `QuotesChangedHandler`, and everything in the other
services. A wrapper there would add code and remove nothing.

## Code

- Start in 0205, then copy the same files to every episode from the "Added in" one up to 0301.
- Replace the registrations in each `Cardinal.WebApp/Program.cs`, keeping their order.
- `using Cardinal.Messages;` is then unused in `Program.cs` in 0202 and 0203: remove it. 0204 onwards still needs it for
  `QuotesChanged`, so it becomes a new line in 0204.
- Chapter 4's code doesn't change: NServiceBus finds its own handlers.

## Pages

- **0202:** show `VehicleHandlerExtensions.cs` after `VehicleHandler.cs`, with a sentence on why it's there (one class,
  three messages, one line in `Program.cs`). Show `ValuationHandlerExtensions.cs` after `ValuationHandler.cs`.
- **0203 and 0205:** show the new extension file before the `Program.cs` excerpt that calls it.
- **0204:** mark the new `using Cardinal.Messages;` where `QuotesChangedHandler` is registered.
- Fix `lines` and `mark_lines` on every `Cardinal.WebApp/Program.cs` excerpt in 0202 to 0301. The numbers all move, and a
  stale one doesn't always fail the build, so check each one against the file.
- **0401:** "Those twelve lines replace thirty" needs a recount. Reword "Every `AddMessageHandler` has gone" if needed, and
  delete the four extension files at the same point: they stop compiling once the handlers move to NServiceBus. Check the `Program.cs` marks against 0301.
- **Line counts:** recount the 0301 column with `wc -l` for `Cardinal.WebApp` and "Everything", in 0401, 0402 and
  `.claude/skills/nservicebus/references/replacing-the-plumbing.md`. In 0204, check that "about 230" for the web app's
  handlers and aggregator is still right.

Scripts aren't touched.

## Before starting

- The `OutboxDispatcher` change is still uncommitted, and overlaps with some of the same pages. Leave it in place, and
  don't commit either change until Dylan says so. Suggest two commits.
- Save a copy of this plan as `.claude/plans/message-handler-extensions.md`, as the project's conventions ask.

## Verification

1. Run `dotnet test` in 0202, 0203, 0204, 0205 and 0301, in parallel. Docker must be running.
2. Those tests remove our background workers, so they can miss a lost registration. In a scratch copy, list the
   `IMessageHandler<>` and `MessageConsumer<>` registrations before and after the change, for each episode. The two
   lists must be identical.
3. Run `bundle exec jekyll build` to a scratch folder, then read every changed excerpt in the built pages, to check
   that the right lines are shown and marked.
4. `git grep` for `AddMessageHandler<` in each web app's `Program.cs`: only `QuotesChanged` should be left.
