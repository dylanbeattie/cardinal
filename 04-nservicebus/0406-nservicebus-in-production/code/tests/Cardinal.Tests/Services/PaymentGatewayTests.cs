using System.Net;
using Cardinal.Messages;
using Cardinal.PaymentGateway;
using NServiceBus.Testing;

namespace Cardinal.Tests.Services;

public sealed class PaymentGatewayTests()
	: ServiceTest(
		("Payments:Url", "http://localhost:5241"),
		("Payments:ApiKey", "cardinal-payments-demo-key")
	) {

	private readonly Guid purchase = Guid.NewGuid();

	[Fact]
	public async Task A_payment_is_confirmed() {
		(await Check()).ShouldBe(new PaymentConfirmed(purchase, "pay_1"));

		External.RequestTo(FakeExternalServices.PAYMENT_CHECK).Authorization
			.ShouldBe("Bearer cardinal-payments-demo-key");
	}

	[Theory]
	[InlineData("cancelled")]
	[InlineData("expired")]
	public async Task A_customer_who_cant_pay_any_more_hasnt_paid(string status) {
		External.Get(
			FakeExternalServices.PAYMENT_CHECK,
			$$"""{ "id": "ps_1", "status": "{{status}}" }"""
		);

		(await Check()).ShouldBe(new PaymentNotMade(purchase));
	}

	[Fact]
	public async Task While_the_customer_can_still_pay_theres_nothing_to_say() {
		External.Get(FakeExternalServices.PAYMENT_CHECK, """{ "id": "ps_1", "status": "open" }""");

		var context = new TestableMessageHandlerContext();
		await Create<CheckPaymentHandler>(Create<PaymentClient>())
			.Handle(new(purchase, "ps_1"), context);

		context.PublishedMessages.ShouldBeEmpty();
	}

	[Fact]
	public async Task A_payment_is_refunded()
		=> (await Refund()).ShouldBe(new PaymentRefunded(purchase));

	[Fact]
	public async Task A_payment_thats_already_been_refunded_counts_as_refunded() {
		External.Post(FakeExternalServices.PAYMENT_REFUND, "", HttpStatusCode.Conflict);
		External.Get(
			FakeExternalServices.PAYMENT_CHECK,
			"""{ "id": "ps_1", "status": "refunded", "paymentReference": "pay_1" }"""
		);

		(await Refund()).ShouldBe(new PaymentRefunded(purchase));
	}

	[Fact]
	public async Task A_refund_that_does_not_work_is_never_reported_as_done() {
		External.Post(FakeExternalServices.PAYMENT_REFUND, "", HttpStatusCode.InternalServerError);

		await Should.ThrowAsync<HttpRequestException>(Refund);

		Bus.Messages.ShouldBeEmpty();
	}

	private Task<object> Check()
		=> Handle<CheckPaymentHandler, CheckPayment>(new(purchase, "ps_1"), Create<PaymentClient>());

	private Task<object> Refund()
		=> Handle<RefundPaymentHandler, RefundPayment>(new(purchase, "ps_1"), Create<PaymentClient>());
}