using Cardinal.Messages;
using Cardinal.WebApp.Data;

namespace Cardinal.WebApp.Purchases;

/// <summary>Gets a customer insured once they've paid, or gives their money back.</summary>
public class PurchaseSaga(
	IConfiguration configuration,
	ILogger<PurchaseSaga> logger
) : Saga<PurchaseSagaData>,
	IAmStartedByMessages<StartPurchase>,
	IHandleTimeouts<PaymentCheckDue>,
	IHandleMessages<PaymentConfirmed>,
	IHandleMessages<PaymentNotMade>,
	IHandleMessages<PolicyActivated>,
	IHandleTimeouts<PolicyDeadline>,
	IHandleMessages<PaymentRefunded> {

	protected override void ConfigureHowToFindSaga(SagaPropertyMapper<PurchaseSagaData> mapper) {
		mapper.ConfigureNotFoundHandler<LatePolicyHandler>();
		mapper.MapSaga(saga => saga.PurchaseId)
			.ToMessage<StartPurchase>(message => message.PurchaseId)
			.ToMessage<PaymentConfirmed>(message => message.PurchaseId)
			.ToMessage<PaymentNotMade>(message => message.PurchaseId)
			.ToMessage<PolicyActivated>(message => message.PurchaseId)
			.ToMessage<PaymentRefunded>(message => message.PurchaseId);
	}

	public Task Handle(StartPurchase message, IMessageHandlerContext context) {
		Data.SessionId = message.SessionId;
		Data.Insurer = message.Insurer;
		Data.QuoteReference = message.QuoteReference;
		return CheckPaymentLaterAsync(context);
	}

	/// <summary>The customer might have paid, and never come back to tell us.</summary>
	public async Task Timeout(PaymentCheckDue timeout, IMessageHandlerContext context) {
		if (Data.PaymentReference is not null) return;
		await context.Send(new CheckPayment(Data.PurchaseId, Data.SessionId));
		await CheckPaymentLaterAsync(context);
	}

	public async Task Handle(PaymentConfirmed message, IMessageHandlerContext context) {
		// We might have asked twice, and been told twice.
		if (Data.PaymentReference is not null) return;
		Data.PaymentReference = message.PaymentReference;

		var activateWithin = configuration.GetValue("Policies:ActivateWithinSeconds", 30);
		await context.Publish(new PolicyPaidFor(
			Data.PurchaseId,
			Data.Insurer,
			Data.QuoteReference,
			message.PaymentReference,
			DateTimeOffset.UtcNow.AddSeconds(activateWithin)
		));
		var refundAfter = configuration.GetValue("Policies:RefundAfterSeconds", 45);
		await RequestTimeout<PolicyDeadline>(context, TimeSpan.FromSeconds(refundAfter));
		await UpdateAsync(PurchaseState.Activating, context);
	}

	public async Task Handle(PaymentNotMade message, IMessageHandlerContext context) {
		if (Data.PaymentReference is not null) return;
		await UpdateAsync(PurchaseState.Cancelled, context);
		MarkAsComplete();
	}

	public async Task Handle(PolicyActivated message, IMessageHandlerContext context) {
		if (Data.IsRefunding) {
			logger.LogError(
				"Purchase {Purchase} has a policy, {Policy}, and we're giving their money back.",
				Data.PurchaseId,
				message.PolicyNumber
			);
			return;
		}
		await UpdateAsync(PurchaseState.Completed, context, message.PolicyNumber);
		MarkAsComplete();
	}

	/// <summary>We've taken their money, and they're not insured. Give it back.</summary>
	public async Task Timeout(PolicyDeadline timeout, IMessageHandlerContext context) {
		Data.IsRefunding = true;
		await context.Send(new RefundPayment(Data.PurchaseId, Data.SessionId));
		await UpdateAsync(PurchaseState.Refunding, context);
	}

	public async Task Handle(PaymentRefunded message, IMessageHandlerContext context) {
		await UpdateAsync(PurchaseState.Refunded, context);
		MarkAsComplete();
	}

	/// <summary>The saga decides, and somebody else does the work.</summary>
	private Task UpdateAsync(
		PurchaseState state,
		IMessageHandlerContext context,
		string? policyNumber = null
	)
		=> context.SendLocal(
			new UpdatePurchase(Data.PurchaseId, state, Data.PaymentReference, policyNumber)
		);

	private Task CheckPaymentLaterAsync(IMessageHandlerContext context) {
		var seconds = configuration.GetValue("Payments:CheckEverySeconds", 60);
		return RequestTimeout<PaymentCheckDue>(context, TimeSpan.FromSeconds(seconds));
	}
}

public class PurchaseSagaData : ContainSagaData {
	public Guid PurchaseId { get; set; }
	public string SessionId { get; set; } = "";
	public string Insurer { get; set; } = "";
	public string QuoteReference { get; set; } = "";
	public string? PaymentReference { get; set; }
	public bool IsRefunding { get; set; }
}

public record PaymentCheckDue;

public record PolicyDeadline;