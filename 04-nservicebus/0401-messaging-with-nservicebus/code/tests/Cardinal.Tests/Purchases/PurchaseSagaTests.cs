using Cardinal.Messages;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Messaging;
using Cardinal.WebApp.Purchases;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Cardinal.Tests.Purchases;

public sealed class PurchaseSagaTests : IDisposable {
	private readonly CardinalApp app = new();

	[Fact]
	public async Task When_the_customer_has_paid_we_ask_the_insurer_for_the_policy() {
		var id = app.SavePurchase(PurchaseState.AwaitingPayment);

		await app.Receive(new PaymentConfirmed(id, "pay_1"));

		StateOf(id).ShouldBe(PurchaseState.Activating);
		var paid = app.Bus.Messages.ShouldHaveSingleItem().ShouldBeOfType<PolicyPaidFor>();
		paid.ShouldBe(new(id, "Aardvark", "AQ-1", "pay_1", paid.ActivateBefore));
		(paid.ActivateBefore - DateTimeOffset.UtcNow).TotalSeconds.ShouldBe(30, 5);
		app.Bus.Later.ShouldHaveSingleItem().ShouldBe(new StopWaitingForPolicy(id));
	}

	[Fact]
	public async Task When_the_policy_is_active_the_customer_gets_an_email() {
		var id = app.SavePurchase(PurchaseState.Activating);

		await app.Receive(new PolicyActivated(id, "AP-1"));

		StateOf(id).ShouldBe(PurchaseState.Completed);
		app.Query(db => db.Quotes.Single()).PolicyNumber.ShouldBe("AP-1");
		var email = app.Bus.Emails.ShouldHaveSingleItem();
		email.To.ShouldBe("alex@example.com");
		email.Body.ShouldContain("SEAT IBIZA, AB12CDE, is insured with Aardvark");
		email.Body.ShouldContain("Policy number: AP-1");
		email.Body.ShouldContain("You paid: £207.52");
		email.Body.ShouldContain("Payment reference: pay_1");
	}

	[Fact]
	public async Task If_the_insurer_lets_us_down_the_customer_gets_their_money_back() {
		var id = app.SavePurchase(PurchaseState.Activating);

		await app.Receive(new StopWaitingForPolicy(id));
		StateOf(id).ShouldBe(PurchaseState.Refunding);
		app.Bus.Messages.ShouldHaveSingleItem().ShouldBe(new RefundPayment(id, "ps_1"));

		await app.Receive(new PaymentRefunded(id));
		StateOf(id).ShouldBe(PurchaseState.Refunded);
		app.Bus.Emails
			.ShouldHaveSingleItem().Body
			.ShouldContain("YOU ARE NOT INSURED. We've refunded your £207.52.");
	}

	[Fact]
	public async Task Once_theyre_insured_we_dont_give_their_money_back() {
		var id = app.SavePurchase(PurchaseState.Completed);

		await app.Receive(new StopWaitingForPolicy(id));

		StateOf(id).ShouldBe(PurchaseState.Completed);
		app.Bus.Messages.ShouldBeEmpty();
	}

	[Fact]
	public async Task If_the_customer_does_not_pay_thats_the_end_of_it() {
		var id = app.SavePurchase(PurchaseState.AwaitingPayment);

		await app.Receive(new PaymentNotMade(id));

		StateOf(id).ShouldBe(PurchaseState.Cancelled);
		app.Bus.Messages.ShouldBeEmpty();
	}

	[Fact]
	public async Task Hearing_about_the_payment_twice_only_activates_one_policy() {
		var id = app.SavePurchase(PurchaseState.AwaitingPayment);

		await app.Receive(new PaymentConfirmed(id, "pay_1"));
		await app.Receive(new PaymentConfirmed(id, "pay_1"));

		app.Bus.Messages.ShouldHaveSingleItem();
	}

	[Fact]
	public async Task A_message_that_arrives_too_late_changes_nothing() {
		var id = app.SavePurchase(PurchaseState.Refunded);

		await app.Receive(new PolicyActivated(id, "AP-1"));

		StateOf(id).ShouldBe(PurchaseState.Refunded);
		app.Bus.Messages.ShouldBeEmpty();
	}

	[Fact]
	public async Task If_we_havent_heard_about_a_payment_we_ask_again() {
		var overdue = app.SavePurchase(
			PurchaseState.AwaitingPayment,
			purchase => purchase.NextCheckAt = DateTime.UtcNow.AddSeconds(-1)
		);
		app.SavePurchase(
			PurchaseState.AwaitingPayment,
			purchase => purchase.NextCheckAt = DateTime.UtcNow.AddSeconds(60)
		);

		await CheckOverduePayments();
		await CheckOverduePayments();

		app.Bus.Messages.ShouldHaveSingleItem().ShouldBe(new CheckPayment(overdue, "ps_1"));
	}

	[Fact]
	public async Task Two_changes_at_once_cant_both_be_saved() {
		var id = app.SavePurchase(PurchaseState.AwaitingPayment);
		using var first = app.Services.CreateScope();
		using var second = app.Services.CreateScope();
		var firstDb = first.ServiceProvider.GetRequiredService<CardinalDbContext>();
		var secondDb = second.ServiceProvider.GetRequiredService<CardinalDbContext>();
		(await firstDb.Purchases.FindAsync([id], TestContext.Current.CancellationToken))!
			.MoveTo(PurchaseState.Activating);
		(await secondDb.Purchases.FindAsync([id], TestContext.Current.CancellationToken))!
			.MoveTo(PurchaseState.Cancelled);

		await firstDb.SaveChangesAsync(TestContext.Current.CancellationToken);
		await Should.ThrowAsync<DbUpdateConcurrencyException>(
			() => secondDb.SaveChangesAsync(TestContext.Current.CancellationToken)
		);

		StateOf(id).ShouldBe(PurchaseState.Activating);
	}

	private PurchaseState StateOf(Guid id) => app.Query(db => db.Purchases.Find(id)!.State);

	private async Task CheckOverduePayments() {
		await using var scope = app.Services.CreateAsyncScope();
		await scope.ServiceProvider
			.GetRequiredService<PaymentChecker>()
			.CheckOverduePaymentsAsync(TestContext.Current.CancellationToken);
	}

	public void Dispose() => app.Dispose();
}