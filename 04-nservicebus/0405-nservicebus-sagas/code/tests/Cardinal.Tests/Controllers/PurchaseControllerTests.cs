using System.Net;
using System.Text.Json;
using Cardinal.Messages;
using Cardinal.WebApp.Controllers;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Purchases;
using Microsoft.AspNetCore.Mvc;

namespace Cardinal.Tests.Controllers;

public sealed class PurchaseControllerTests : IDisposable {
	private readonly CardinalApp app = new();

	[Fact]
	public async Task Buying_a_policy_sends_the_customer_to_pay() {
		var result = await Buy(app.SaveQuote("Aardvark", "AQ-1"));

		result.ShouldBeOfType<RedirectResult>().Url.ShouldBe(FakeExternalServices.PAYMENT_PAGE);
		var purchase = ThePurchase();
		purchase.State.ShouldBe(PurchaseState.AwaitingPayment);
		purchase.PaymentSessionId.ShouldBe("ps_1");
		app.Bus.Messages.ShouldHaveSingleItem()
			.ShouldBe(new StartPurchase(purchase.Id, "ps_1", "Aardvark", "AQ-1"));
		var request = app.External.RequestTo(FakeExternalServices.PAYMENT_CREATE);
		request.Authorization.ShouldBe("Bearer cardinal-payments-demo-key");
		var body = JsonDocument.Parse(request.Body).RootElement;
		body.GetProperty("amount").GetInt64().ShouldBe(20752);
		body.GetProperty("reference").GetGuid().ShouldBe(purchase.Id);
		body.GetProperty("successUrl")
			.GetString()
			.ShouldBe($"https://localhost/purchase/{purchase.Id}/return");
		body.GetProperty("cancelUrl")
			.GetString()
			.ShouldBe($"https://localhost/purchase/{purchase.Id}/return");
	}

	[Fact]
	public async Task A_declined_quote_cannot_be_bought()
		=> (await Buy(app.SaveQuote("Aardvark", "AQ-1", quote => quote.AnnualPremium = null)))
			.ShouldBeOfType<NotFoundResult>();

	[Fact]
	public async Task Clicking_twice_goes_to_the_same_payment_page() {
		var quote = app.SaveQuote("Aardvark", "AQ-1");

		await Buy(quote);
		(await Buy(quote))
			.ShouldBeOfType<RedirectResult>().Url
			.ShouldBe(FakeExternalServices.PAYMENT_PAGE);

		app.External.Requests.ShouldHaveSingleItem();
		ThePurchase().Attempt.ShouldBe(1);
	}

	[Theory]
	[InlineData(PurchaseState.Activating)]
	[InlineData(PurchaseState.Refunding)]
	[InlineData(PurchaseState.Completed)]
	public async Task A_customer_who_has_paid_cant_pay_again(PurchaseState state) {
		app.SavePurchase(state);

		(await Buy(ThePurchase().QuoteId))
			.ShouldBeOfType<RedirectToActionResult>().ActionName
			.ShouldBe("Progress");

		app.External.Requests.ShouldBeEmpty();
	}

	[Theory]
	[InlineData(PurchaseState.Cancelled)]
	[InlineData(PurchaseState.Refunded)]
	public async Task A_customer_who_hasnt_been_charged_can_try_again(PurchaseState state) {
		app.SavePurchase(state);
		var quote = ThePurchase().QuoteId;

		(await Buy(quote)).ShouldBeOfType<RedirectResult>();

		app.Query(db => db.Purchases.Select(purchase => purchase.Attempt).ToList())
			.ShouldBe([1, 2], ignoreOrder: true);
	}

	[Fact]
	public async Task If_the_payment_service_fails_the_customer_can_try_again() {
		app.External.Post(FakeExternalServices.PAYMENT_CREATE, "", HttpStatusCode.InternalServerError);
		var quote = app.SaveQuote("Aardvark", "AQ-1");
		await Should.ThrowAsync<HttpRequestException>(() => Buy(quote));
		ThePurchase().State.ShouldBe(PurchaseState.Starting);

		app.External.Post(
			FakeExternalServices.PAYMENT_CREATE,
			"""{ "id": "ps_1", "paymentUrl": "http://localhost:5241/pay/ps_1" }"""
		);
		(await Buy(quote)).ShouldBeOfType<RedirectResult>();

		ThePurchase().State.ShouldBe(PurchaseState.AwaitingPayment);
	}

	[Fact]
	public async Task Coming_back_from_the_payment_page_only_asks_a_question() {
		var id = app.SavePurchase(PurchaseState.AwaitingPayment);

		(await app.CreateController<PurchaseController>().Return(id))
			.ShouldBeOfType<RedirectToActionResult>().ActionName
			.ShouldBe("Progress");

		app.Bus.Messages.ShouldHaveSingleItem().ShouldBe(new CheckPayment(id, "ps_1"));
		ThePurchase().State.ShouldBe(PurchaseState.AwaitingPayment);
	}

	private Task<IActionResult> Buy(Guid quoteId)
		=> app.CreateController<PurchaseController>().Buy(quoteId);

	private Purchase ThePurchase() => app.Query(db => db.Purchases.Single());

	public void Dispose() => app.Dispose();
}