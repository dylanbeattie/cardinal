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
	public void Paying_activates_the_policy(
		string insurer,
		string reference,
		string url,
		string policyNumber
	) {
		var id = app.SaveQuote(insurer, reference, quote => quote.PaymentSessionId = "ps_1");

		app.CreateController<PaymentController>().Complete(id).ShouldBeOfType<ViewResult>();

		app.External.RequestTo(url).Body.ShouldContain("pay_1");
		var quote = app.Query(db => db.Quotes.Single());
		quote.PaymentReference.ShouldBe("pay_1");
		quote.PolicyNumber.ShouldBe(policyNumber);
	}

	[Fact]
	public void Nothing_is_activated_until_the_customer_has_paid() {
		app.External.Get(
			FakeExternalServices.PAYMENT_CHECK,
			"""{ "id": "ps_1", "status": "open", "paymentUrl": "" }"""
		);
		var id = app.SaveQuote("Aardvark", "AQ-1", quote => quote.PaymentSessionId = "ps_1");

		app.CreateController<PaymentController>()
			.Complete(id)
			.ShouldBeOfType<RedirectToActionResult>().ActionName
			.ShouldBe("Quotes");

		app.External.Requests.ShouldHaveSingleItem().Url.ShouldBe(FakeExternalServices.PAYMENT_CHECK);
		app.Mail.Sent.ShouldBeEmpty();
	}

	[Fact]
	public void Buying_a_policy_sends_a_confirmation_email() {
		var id = app.SaveQuote("Aardvark", "AQ-1", quote => quote.PaymentSessionId = "ps_1");

		app.CreateController<PaymentController>().Complete(id);

		var email = app.Mail.Sent.ShouldHaveSingleItem();
		email.To.ShouldBe("alex@example.com");
		email.Subject.ShouldBe("Your car insurance policy");
		email.Body.ShouldContain("SEAT IBIZA, AB12CDE, is insured with Aardvark");
		email.Body.ShouldContain("Policy number: AP-1");
		email.Body.ShouldContain("You paid: £207.52");
		email.Body.ShouldContain("Payment reference: pay_1");
	}

	[Fact]
	public void Refreshing_the_confirmation_page_sends_the_email_again() {
		var id = app.SaveQuote("Aardvark", "AQ-1", quote => quote.PaymentSessionId = "ps_1");

		app.CreateController<PaymentController>().Complete(id);
		app.CreateController<PaymentController>().Complete(id);

		app.Mail.Sent.Count.ShouldBe(2);
	}

	[Fact]
	public void If_the_mail_server_is_down_we_still_save_the_policy() {
		app.Mail.IsDown = true;
		var id = app.SaveQuote("Aardvark", "AQ-1", quote => quote.PaymentSessionId = "ps_1");

		Should.Throw<IOException>(() => app.CreateController<PaymentController>().Complete(id));

		app.Query(db => db.Quotes.Single()).PolicyNumber.ShouldBe("AP-1");
	}

	[Fact]
	public void If_activation_fails_we_have_no_record_of_the_payment() {
		app.External.Post(
			FakeExternalServices.AARDVARK_ACTIVATE,
			"",
			HttpStatusCode.InternalServerError
		);
		var id = app.SaveQuote("Aardvark", "AQ-1", quote => quote.PaymentSessionId = "ps_1");

		Should.Throw<HttpRequestException>(
			() => app.CreateController<PaymentController>().Complete(id)
		);

		var quote = app.Query(db => db.Quotes.Single());
		quote.PaymentReference.ShouldBeNull();
		quote.PolicyNumber.ShouldBeNull();
		app.Mail.Sent.ShouldBeEmpty();
	}

	public void Dispose() => app.Dispose();
}