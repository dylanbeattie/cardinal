using Cardinal.WebApp.Data;
using Cardinal.WebApp.Purchases;

namespace Cardinal.Tests.Purchases;

/// <summary>What the customer sees while the saga decides.</summary>
public sealed class UpdatePurchaseTests : IDisposable {
	private readonly CardinalApp app = new();

	[Fact]
	public async Task When_the_policy_is_active_the_customer_gets_an_email() {
		var id = app.SavePurchase(PurchaseState.Activating);

		await app.Receive(new UpdatePurchase(id, PurchaseState.Completed, "pay_1", "AP-1"));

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
	public async Task When_we_refund_the_payment_the_email_says_theyre_not_insured() {
		var id = app.SavePurchase(PurchaseState.Refunding);

		await app.Receive(new UpdatePurchase(id, PurchaseState.Refunded, "pay_1", null));

		StateOf(id).ShouldBe(PurchaseState.Refunded);
		app.Bus.Emails
			.ShouldHaveSingleItem().Body
			.ShouldContain("YOU ARE NOT INSURED. We've refunded your £207.52.");
	}

	[Fact]
	public async Task A_purchase_never_goes_backwards() {
		var id = app.SavePurchase(PurchaseState.AwaitingPayment);

		await Task.WhenAll(
			app.Receive(new UpdatePurchase(id, PurchaseState.Completed, "pay_1", "AP-1")),
			app.Receive(new UpdatePurchase(id, PurchaseState.Activating, "pay_1", null))
		);

		StateOf(id).ShouldBe(PurchaseState.Completed);
		app.Query(db => db.Quotes.Single()).PolicyNumber.ShouldBe("AP-1");
		app.Bus.Emails.ShouldHaveSingleItem();
	}

	private PurchaseState StateOf(Guid id) => app.Query(db => db.Purchases.Find(id)!.State);

	public void Dispose() => app.Dispose();
}