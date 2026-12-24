# Sagas

## Contents

- Rules
- The quotes saga
- The purchase saga
- What changes in the web app

## Rules

These come from the showcase's `BestLoanPolicy` and from NServiceBus's documentation.

- One file has the saga, then its data class, then its timeout messages.
- The data class inherits `ContainSagaData` and has only what the saga needs to make decisions.
- `ConfigureHowToFindSaga` maps every message, in one `MapSaga(...).ToMessage<...>` chain. No `if`s: the SQL scripts are
  generated from it when we build. NServiceBus fills in the mapped property of a new saga for us.
- Only the messages that can come first use `IAmStartedByMessages`. If a message arrives for a saga that doesn't exist,
  NServiceBus ignores it. That replaces most of the state checks in `PurchaseSaga.FindAsync`.
- **A saga makes decisions, and does nothing else.** It doesn't use the database or call other services. It sends
  messages, and handlers do the work. The saga's row is locked while its handler runs, so anything slow holds up the
  next message.
- `RequestTimeout<T>` replaces a `BackgroundService` that polls the database. Timeouts can't be cancelled: they're
  ignored if the saga has finished, and otherwise the saga has to check whether they still matter.
- `MarkAsComplete()` **deletes** the saga's data. Anything a page needs to show has to be in our own tables first.
- Put decisions that aren't about messaging in a plain class, like the showcase's `IQuoteAggregator`, if there's enough
  to test. Don't add an interface that only has one implementation.
- Business numbers, such as how long to wait, come from configuration, as in 0205.

## The Quotes Saga

This replaces `QuoteAggregator`'s counting and `QuoteDeadlineWorker`. The controller sends `GetQuotes` instead of
publishing `QuoteRequested`, and the saga publishes it. That way the insurers reply to the saga's endpoint.

`GetQuotes` and `QuotesFinished` don't exist in 0205, so `Cardinal.WebApp` has to define them. They never leave the
web app. `GetQuotes` still needs a route, to `Cardinal.WebApp`.

```csharp
// src/Cardinal.WebApp/Quotes/QuotesSaga.cs
using Cardinal.Messages;

namespace Cardinal.WebApp.Quotes;

/// <summary>Waits for the insurers to answer, and decides when we've waited long enough.</summary>
public class QuotesSaga(IConfiguration configuration) : Saga<QuotesSagaData>,
	IAmStartedByMessages<GetQuotes>,
	IHandleMessages<QuoteReceived>,
	IHandleMessages<QuoteDeclined>,
	IHandleTimeouts<QuoteDeadline> {

	protected override void ConfigureHowToFindSaga(SagaPropertyMapper<QuotesSagaData> mapper)
		=> mapper.MapSaga(saga => saga.RoundId)
			.ToMessage<GetQuotes>(message => message.Details.RoundId)
			.ToMessage<QuoteReceived>(message => message.RoundId)
			.ToMessage<QuoteDeclined>(message => message.RoundId);

	public async Task Handle(GetQuotes message, IMessageHandlerContext context) {
		await context.Publish(message.Details);
		var seconds = configuration.GetValue("Quotes:DeadlineSeconds", 30);
		await RequestTimeout<QuoteDeadline>(context, TimeSpan.FromSeconds(seconds));
	}

	public Task Handle(QuoteReceived message, IMessageHandlerContext context)
		=> AddAnswerAsync(message.Insurer, context);

	public Task Handle(QuoteDeclined message, IMessageHandlerContext context)
		=> AddAnswerAsync(message.Insurer, context);

	public Task Timeout(QuoteDeadline timeout, IMessageHandlerContext context)
		=> FinishAsync(context);

	private async Task AddAnswerAsync(string insurer, IMessageHandlerContext context) {
		if (!Data.Answered.Contains(insurer)) Data.Answered.Add(insurer);
		var asked = configuration.GetValue("Quotes:InsurersAsked", 3);
		if (Data.Answered.Count >= asked) await FinishAsync(context);
	}

	private async Task FinishAsync(IMessageHandlerContext context) {
		await context.Publish(new QuotesFinished(Data.RoundId));
		MarkAsComplete();
	}
}

public class QuotesSagaData : ContainSagaData {
	public Guid RoundId { get; set; }
	public List<string> Answered { get; set; } = [];
}

public record QuoteDeadline;
```

A handler for `QuoteReceived` saves the quote, in the same transaction as the saga: NServiceBus gives a message to every
handler in the endpoint. A handler for `QuotesFinished` writes the email, using the database.

## The Purchase Saga

This replaces `PurchaseSaga`, `PaymentChecker` and `PaymentCheckWorker`. The important parts:

```csharp
// src/Cardinal.WebApp/Purchases/PurchaseSaga.cs
using Cardinal.Messages;

namespace Cardinal.WebApp.Purchases;

/// <summary>Gets a customer insured once they've paid, or gives their money back.</summary>
public class PurchaseSaga(IConfiguration configuration) : Saga<PurchaseSagaData>,
	IAmStartedByMessages<StartPurchase>,
	IHandleMessages<PaymentConfirmed>,
	IHandleMessages<PaymentNotMade>,
	IHandleMessages<PolicyActivated>,
	IHandleMessages<PolicyActivationFailed>,
	IHandleMessages<PaymentRefunded>,
	IHandleTimeouts<PaymentCheckDue> {

	protected override void ConfigureHowToFindSaga(SagaPropertyMapper<PurchaseSagaData> mapper)
		=> mapper.MapSaga(saga => saga.PurchaseId)
			.ToMessage<StartPurchase>(message => message.PurchaseId)
			.ToMessage<PaymentConfirmed>(message => message.PurchaseId)
			.ToMessage<PaymentNotMade>(message => message.PurchaseId)
			.ToMessage<PolicyActivated>(message => message.PurchaseId)
			.ToMessage<PolicyActivationFailed>(message => message.PurchaseId)
			.ToMessage<PaymentRefunded>(message => message.PurchaseId);

	public Task Handle(StartPurchase message, IMessageHandlerContext context) {
		Data.SessionId = message.SessionId;
		Data.Insurer = message.Insurer;
		Data.QuoteReference = message.QuoteReference;
		return CheckAgainLaterAsync(context);
	}

	/// <summary>The customer might have paid, and never come back to tell us.</summary>
	public async Task Timeout(PaymentCheckDue timeout, IMessageHandlerContext context) {
		if (Data.HasPaid) return;
		await context.Send(new CheckPayment(Data.PurchaseId, Data.SessionId));
		await CheckAgainLaterAsync(context);
	}

	public async Task Handle(PaymentConfirmed message, IMessageHandlerContext context) {
		// We might have asked twice, and been told twice.
		if (Data.HasPaid) return;
		Data.HasPaid = true;
		await context.Publish(new PolicyPaidFor(
			Data.PurchaseId,
			Data.Insurer,
			Data.QuoteReference,
			message.PaymentReference
		));
	}

	public Task Handle(PaymentNotMade message, IMessageHandlerContext context) {
		if (!Data.HasPaid) MarkAsComplete();
		return Task.CompletedTask;
	}

	public Task Handle(PolicyActivated message, IMessageHandlerContext context) {
		MarkAsComplete();
		return Task.CompletedTask;
	}

	/// <summary>We've taken their money, and they're not insured. Give it back.</summary>
	public Task Handle(PolicyActivationFailed message, IMessageHandlerContext context)
		=> context.Send(new RefundPayment(Data.PurchaseId, Data.SessionId));

	public Task Handle(PaymentRefunded message, IMessageHandlerContext context) {
		MarkAsComplete();
		return Task.CompletedTask;
	}

	private Task CheckAgainLaterAsync(IMessageHandlerContext context) {
		var seconds = configuration.GetValue("Payments:CheckEverySeconds", 60);
		return RequestTimeout<PaymentCheckDue>(context, TimeSpan.FromSeconds(seconds));
	}
}

public class PurchaseSagaData : ContainSagaData {
	public Guid PurchaseId { get; set; }
	public string SessionId { get; set; } = "";
	public string Insurer { get; set; } = "";
	public string QuoteReference { get; set; } = "";
	public bool HasPaid { get; set; }
}

public record PaymentCheckDue;
```

- `StartPurchase` is new, and private to the web app: `StartPurchase(Guid PurchaseId, string SessionId, string Insurer,
  string QuoteReference)`.
- `RefundPayment` has no `catch`, as in 0205. If it keeps failing, it goes to the error queue and shows up in
  ServicePulse, where a person can retry it.
- `PolicyActivationFailed` is a business decision, so the quote service still has to publish it. After every retry has
  failed, somebody has to decide to refund, and the error queue won't. This is still
  open: see "Decisions" in `SKILL.md`.

## What Changes in the Web App

The `Purchases` table stays, but only for the pages to read. An ordinary handler keeps it up to date from the same
messages. It isn't the saga's memory any more, so its `NextCheckAt` and `Version` columns can go; check that nothing
else uses `Version` first.

Sent and replied messages from a saga, and the handlers' changes to the tables, are all in one transaction with the
outbox.
