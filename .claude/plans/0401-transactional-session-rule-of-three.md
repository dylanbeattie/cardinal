# 0401: Show the Transactional Session Before Hiding It

(The previous plan, "Same Capabilities, on NServiceBus", is finished. Its copy is `.claude/plans/0401-same-capabilities.md`.)

## Context

In 0401, `[SendsMessages]` opens and commits NServiceBus's transactional session out of sight, so `Send` and
`SaveChangesAsync` look like magic. Dylan wants the rule of three instead: write the pattern out the first time, and
again the second time. The third time, introduce Particular's own attribute, `[RequiresTransactionalSession]`, and use it
from then on. Changing the first two to use the attribute is an exercise for the reader.

The attribute is from Particular's sample:
https://docs.particular.net/samples/transactional-session/aspnetcore-webapi/. It replaces our `[SendsMessages]`, which
does the same job under another name.

## Which Action Is Which

| | Action | In the completed code |
|---|---|---|
| 1st | `HomeController.Index` (POST) | Written out |
| 2nd | `QuoteController.Lookup` | Written out |
| 3rd | `QuoteController.Cover` (POST) | `[RequiresTransactionalSession]`, introduced here |
| 4th, 5th | `PurchaseController.Return`, `RetrieveController.Index` (POST) | `[RequiresTransactionalSession]` |

This is the order they already come in on the page.

## The Written-Out Version

```csharp
[HttpPost]
public async Task<IActionResult> Index(RegistrationForm form) {
	if (!ModelState.IsValid) return View(form);

	// Start a transaction. Until we commit it, nothing's saved, and nothing's sent.
	await session.Open(new SqlPersistenceOpenSessionOptions {
		// The default is two seconds, and customers are waiting.
		CommitDelayIncrement = TimeSpan.FromMilliseconds(500)
	});

	// Save our own changes in the same transaction.
	var sql = session.SynchronizedStorageSession.SqlPersistenceSession();
	db.Database.SetDbConnection(sql.Connection);
	db.Database.UseTransaction(sql.Transaction);

	var request = new QuoteRequest { Registration = form.Registration! };
	db.QuoteRequests.Add(request);
	await session.Send(new LookupVehicle(request.Id, request.Registration));
	await db.SaveChangesAsync();

	await session.Commit();
	return RedirectToAction("Vehicle", "Quote", new { id = request.Id });
}
```

- The middle step is needed because the controller already has its `CardinalDbContext` before the session is open. The
  attribute runs before the controller is created, so `AddDatabase` does this step for it. That's the reason it's a
  resource filter, and the page should say so.
- `Lookup` opens the session **before** `Find`: EF Core can't change a connection that's in use, and the read belongs in
  the transaction. Its early returns don't commit, so nothing changes.
- No helper method for any of this. The repetition is the point.
- In `HomeController` and `QuoteController`, rename `bus` to `session`. The other two keep `bus`:
  `PurchaseController.Buy` already has a local variable called `session`.

## The Attribute

`Messaging/RequiresTransactionalSessionAttribute.cs` replaces `SendsMessagesAttribute.cs`. It's Particular's code, in our
formatting:

```csharp
[AttributeUsage(AttributeTargets.Method)]
public sealed class RequiresTransactionalSessionAttribute()
	: TypeFilterAttribute(typeof(TransactionalSessionFilter)) {

	private class TransactionalSessionFilter(ITransactionalSession session) : IAsyncResourceFilter {
		public async Task OnResourceExecutionAsync(
			ResourceExecutingContext context,
			ResourceExecutionDelegate next
		) {
			await session.Open(new SqlPersistenceOpenSessionOptions {
				// The default is two seconds, and customers are waiting.
				CommitDelayIncrement = TimeSpan.FromMilliseconds(500)
			});
			var result = await next();
			if (result.Exception is null) await session.Commit();
		}
	}
}
```

Our differences from the sample, which the page should mention:

- We set `CommitDelayIncrement`. The sample uses the default.
- Our actions call `SaveChangesAsync` themselves. The sample does it in `OnSaveChanges`, during the commit, which hides
  another step.
- The sample also registers the attribute as a service. `TypeFilterAttribute` shouldn't need that: check, and leave it
  out if so.

## Try This First

Nobody has tried `SetDbConnection` on a context that was set up with an `NpgsqlDataSource`. Try it in
`HomeController`, against real PostgreSQL and RabbitMQ. If it doesn't work, stop and tell Dylan, rather than choosing
another pattern.

## Code Changes

- **0401** (`04-nservicebus/0401-messaging-with-nservicebus/code`): `HomeController` and `QuoteController`, as above.
  Replace the attribute, and use the new name in `PurchaseController` and `RetrieveController`. `DatabaseExtensions`
  doesn't change.
- **0402**: it starts from 0401's completed code, so `Index` and `Lookup` get the same change, and keep their
  `StopWaitingForVehicle` lines. The attribute is replaced here too, and calls `session.OpenAsync(...)` as it does now.
  `SessionExtensions.OpenAsync` is still introduced for `StartPurchase`.
- **Tests, both episodes**: `FakeMessageBus.SynchronizedStorageSession` throws, and its `Open` and `Commit` do nothing,
  so the written-out actions would fail. Tests call actions directly, without the attribute. Give the fake a real
  PostgreSQL connection and transaction, from `Open` to `Commit`, through NServiceBus's `ISqlStorageSession`.
  - `FakeMessageBus` is a singleton, so check that a test which opens two sessions still works.
  - Then the existing tests also fail if somebody forgets `Commit`. Prove it by removing each `Commit` in turn.
  - Add a test to `EndpointTests` that posts the home page form with the real session and RabbitMQ, if there isn't one.

## Pages

**`0401/index.md`**

- "Controllers": the problem, then what a transactional session is, then `HomeController` written out and explained in
  the docs' order: open, work, commit. Say what happens if we forget `Commit`: no error, and nothing saved or sent.
- Then `Lookup`, written out again. "We've done this twice now", but don't tidy it up yet.
- "Collecting the Quotes": `Cover` is the third time. Explain the rule of three, introduce
  `RequiresTransactionalSessionAttribute`, link to the sample, and show `Cover` using it. `Return` and the retrieve form use it too, so move that sentence here.
- Keep the `{: .talk }` about the one-second delay, after the first `Commit`.
- New `## Exercise: Use the Attribute Everywhere`, before the existing exercise, with `### Hints`: what can be deleted
  from each action; who shares the connection now; what the attribute does when `Index` is given a form that isn't
  valid; which tests should still pass. It isn't in the completed code, and the page says so.
- Fix "the session attribute" in "Where We've Got To", the line counts, and every `lines`/`mark_lines` that moves.

**`0402/index.md`**

- Replace `[SendsMessages]`, and fix the attribute, `HomeController` and `QuoteController` line ranges, and the counts.
- One sentence for readers who did the exercise: their two actions will be shorter than ours, and that's fine.

**`.claude/skills/nservicebus`**: record the rule of three in "Sending From a Controller", and show both versions in
`references/endpoints.md`. Update `references/testing.md` for the new fake.

Copy this plan to `.claude/plans/0401-transactional-session-rule-of-three.md`. Leave the video scripts alone.

## Verification

- `dotnet build` and `dotnet test` in 0401 and 0402, run at the same time.
- Do the exercise in a scratch copy of 0401: the tests must pass, and every hint must be right.
- Run 0401 under Aspire: a normal purchase; a failed vehicle lookup, then "Try Again" (this is `Lookup`); a double click
  on "Get Quotes". Check that the message goes out about a second after the page is submitted, as before.
- Force an exception between `Send` and `Commit` in `Index`: no row, and no message.
- Nothing in chapter 4 or the skill still says `SendsMessages`.
- `bundle exec jekyll build`, then `check.py` in the scratchpad for lines that should be marked and aren't.
- Nothing is committed or pushed. `sync-board` waits until after a commit.
