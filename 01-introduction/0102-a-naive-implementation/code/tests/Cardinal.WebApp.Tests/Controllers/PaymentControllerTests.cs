using System.Net;
using System.Text.Json;
using Cardinal.WebApp.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace Cardinal.WebApp.Tests.Controllers;

public sealed class PaymentControllerTests : IDisposable {
	private readonly CardinalApp app = new();

	[Fact]
	public void Buying_a_policy_sends_the_customer_to_pay() {
		var id = app.SaveQuote("Aardvark", "AQ-1");

		var result = app.CreateController<PaymentController>().Start(id);

		result.ShouldBeOfType<RedirectResult>().Url.ShouldBe(FakeExternalServices.PAYMENT_PAGE);
		var request = app.External.RequestTo(FakeExternalServices.PAYMENT_CREATE);
		request.Authorization.ShouldBe("Bearer cardinal-payments-demo-key");
		var body = JsonDocument.Parse(request.Body).RootElement;
		body.GetProperty("amount").GetInt64().ShouldBe(20752);
		body.GetProperty("successUrl").GetString().ShouldBe($"https://localhost/payment/{id}/complete");
		body.GetProperty("cancelUrl").GetString().ShouldBe($"https://localhost/payment/{id}/cancelled");
	}

	[Fact]
	public void A_declined_quote_cannot_be_bought() {
		var id = app.SaveQuote("Aardvark", "AQ-1", quote => quote.AnnualPremium = null);

		app.CreateController<PaymentController>().Start(id).ShouldBeOfType<NotFoundResult>();
	}

	[Theory]
	[InlineData("Aardvark", "AQ-1", FakeExternalServices.AARDVARK_ACTIVATE, "AP-1")]
	[InlineData("Bullfrog", "BF1", FakeExternalServices.BULLFROG_BIND, "BFP1")]
	[InlineData("Capybara", "cq_1", FakeExternalServices.CAPYBARA_POLICY, "cp_1")]
	public void Paying_activates_the_policy(string insurer, string reference, string url, string policyNumber) {
		var id = app.SaveQuote(insurer, reference, quote => quote.PaymentSessionId = "ps_1");

		app.CreateController<PaymentController>().Complete(id).ShouldBeOfType<ViewResult>();

		app.External.RequestTo(url).Body.ShouldContain("pay_1");
		var quote = app.Query(db => db.Quotes.Single());
		quote.PaymentReference.ShouldBe("pay_1");
		quote.PolicyNumber.ShouldBe(policyNumber);
	}

	[Fact]
	public void Nothing_is_activated_until_the_customer_has_paid() {
		app.External.Get(FakeExternalServices.PAYMENT_CHECK, """{ "id": "ps_1", "status": "open", "paymentUrl": "" }""");
		var id = app.SaveQuote("Aardvark", "AQ-1", quote => quote.PaymentSessionId = "ps_1");

		app.CreateController<PaymentController>().Complete(id).ShouldBeOfType<RedirectToActionResult>().ActionName.ShouldBe("Quotes");

		app.External.Requests.ShouldHaveSingleItem().Url.ShouldBe(FakeExternalServices.PAYMENT_CHECK);
	}

	[Fact]
	public void If_activation_fails_we_have_no_record_of_the_payment() {
		app.External.Post(FakeExternalServices.AARDVARK_ACTIVATE, "", HttpStatusCode.InternalServerError);
		var id = app.SaveQuote("Aardvark", "AQ-1", quote => quote.PaymentSessionId = "ps_1");

		Should.Throw<HttpRequestException>(() => app.CreateController<PaymentController>().Complete(id));

		var quote = app.Query(db => db.Quotes.Single());
		quote.PaymentReference.ShouldBeNull();
		quote.PolicyNumber.ShouldBeNull();
	}

	public void Dispose() => app.Dispose();
}