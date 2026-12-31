using Cardinal.Messages;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Purchases;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NServiceBus.Testing;
using Result = NServiceBus.Testing.TestableSaga<
	Cardinal.WebApp.Purchases.PurchaseSaga,
	Cardinal.WebApp.Purchases.PurchaseSagaData
>.HandleResult;

namespace Cardinal.Tests.Purchases;

public sealed class PurchaseSagaTests {
	private readonly Guid id = Guid.NewGuid();
	private readonly TestableSaga<PurchaseSaga, PurchaseSagaData> saga = new(
		() => new(new ConfigurationBuilder().Build(), NullLogger<PurchaseSaga>.Instance)
	);

	[Fact]
	public async Task When_the_customer_has_paid_we_ask_the_insurer_for_the_policy() {
		await Start();

		var result = await saga.Handle(new PaymentConfirmed(id, "pay_1"));

		var paid = result.FindPublishedMessage<PolicyPaidFor>()!;
		paid.ShouldBe(new(id, "Aardvark", "AQ-1", "pay_1", paid.ActivateBefore));
		(paid.ActivateBefore - DateTimeOffset.UtcNow).TotalSeconds.ShouldBe(30, 5);
		StateFrom(result).ShouldBe(PurchaseState.Activating);
	}

	[Fact]
	public async Task When_the_policy_is_active_were_finished() {
		await Start();
		await saga.Handle(new PaymentConfirmed(id, "pay_1"));

		var result = await saga.Handle(new PolicyActivated(id, "AP-1"));

		result.FindSentMessage<UpdatePurchase>()
			.ShouldBe(new(id, PurchaseState.Completed, "pay_1", "AP-1"));
		result.Completed.ShouldBeTrue();
		(await Wait(3600)).ShouldBeEmpty();
	}

	[Fact]
	public async Task If_the_insurer_lets_us_down_the_customer_gets_their_money_back() {
		await Start();
		await saga.Handle(new PaymentConfirmed(id, "pay_1"));

		(await Wait(44)).ShouldBeEmpty();
		var deadline = (await Wait(1)).ShouldHaveSingleItem();
		deadline.FindSentMessage<RefundPayment>().ShouldBe(new(id, "ps_1"));
		StateFrom(deadline).ShouldBe(PurchaseState.Refunding);

		var result = await saga.Handle(new PaymentRefunded(id));
		StateFrom(result).ShouldBe(PurchaseState.Refunded);
		result.Completed.ShouldBeTrue();
	}

	[Fact]
	public async Task If_the_policy_turns_up_during_a_refund_we_still_say_theyre_not_insured() {
		await Start();
		await saga.Handle(new PaymentConfirmed(id, "pay_1"));
		await Wait(45);

		var result = await saga.Handle(new PolicyActivated(id, "AP-1"));

		result.FindSentMessage<UpdatePurchase>().ShouldBeNull();
		result.Completed.ShouldBeFalse();
	}

	[Fact]
	public async Task If_the_customer_does_not_pay_thats_the_end_of_it() {
		await Start();

		var result = await saga.Handle(new PaymentNotMade(id));

		StateFrom(result).ShouldBe(PurchaseState.Cancelled);
		result.Completed.ShouldBeTrue();
	}

	[Fact]
	public async Task Hearing_about_the_payment_twice_only_activates_one_policy() {
		await Start();
		await saga.Handle(new PaymentConfirmed(id, "pay_1"));

		(await saga.Handle(new PaymentConfirmed(id, "pay_1")))
			.FindPublishedMessage<PolicyPaidFor>()
			.ShouldBeNull();
	}

	[Fact]
	public async Task Until_the_customer_pays_we_ask_once_a_minute() {
		await Start();

		var results = await Wait(180);

		results.Length.ShouldBe(3);
		results.ShouldAllBe(
			result => result.FindSentMessage<CheckPayment>()! == new CheckPayment(id, "ps_1")
		);
	}

	private Task<Result> Start()
		=> saga.Handle(new StartPurchase(id, "ps_1", "Aardvark", "AQ-1"));

	private Task<Result[]> Wait(int seconds)
		=> saga.AdvanceTime(
			TimeSpan.FromSeconds(seconds),
			cancellationToken: TestContext.Current.CancellationToken
		);

	private static PurchaseState StateFrom(Result result)
		=> result.FindSentMessage<UpdatePurchase>()!.State;
}