using System.Net;
using System.Text.Json;
using System.Xml.Linq;
using Cardinal.Insurers.Aardvark;
using Cardinal.Insurers.Bullfrog;
using Cardinal.Insurers.Capybara;
using Cardinal.Insurers.Common;
using Cardinal.Messages;
using Cardinal.Plumbing;
using NServiceBus.Testing;

namespace Cardinal.Tests.Services;

public sealed class InsurerTests() : ServiceTest(
	("Aardvark:Url", "http://localhost:5238"),
	("Aardvark:Username", "cardinal"),
	("Aardvark:Password", "aardvark-demo-password"),
	("Bullfrog:Url", "http://localhost:5239"), ("Bullfrog:Token", "bullfrog-demo-token"),
	("Capybara:Url", "http://localhost:5240"),
	("Capybara:ClientId", "cardinal"),
	("Capybara:ClientSecret", "capybara-demo-secret")) {

	private readonly QuoteRequested request = new(Guid.NewGuid(),
		new("AB12CDE", "SEAT", "IBIZA", FuelType.Petrol, 2012, 1198, 2125),
		new("Ms", "Alex", "Example", new(1985, 6, 15), LicenceType.FullUk, 15),
		new(CoverType.Comprehensive, 5, new(2027, 1, 1)));

	[Fact]
	public async Task Aardvark_gets_litres_pounds_and_basic_authentication() {
		(await Ask<AardvarkInsurer>())
			.ShouldBe(new QuoteReceived(request.RoundId, "Aardvark", "AQ-1", 207.52m, 250));

		var sent = External.RequestTo(FakeExternalServices.AARDVARK_QUOTE);
		sent.Authorization.ShouldBe("Basic Y2FyZGluYWw6YWFyZHZhcmstZGVtby1wYXNzd29yZA==");
		var body = JsonDocument.Parse(sent.Body).RootElement;
		body.GetProperty("driver").GetProperty("licenceType").GetString().ShouldBe("FULL_UK");
		body.GetProperty("driver").GetProperty("dateOfBirth").GetString().ShouldBe("1985-06-15");
		body.GetProperty("vehicle").GetProperty("engineSizeLitres").GetDecimal().ShouldBe(1.2m);
		body.GetProperty("vehicle").GetProperty("value").GetDecimal().ShouldBe(2125);
		body.GetProperty("cover").GetProperty("type").GetString().ShouldBe("COMPREHENSIVE");
	}

	[Fact]
	public async Task Bullfrog_gets_cc_british_dates_and_a_bearer_token() {
		(await Ask<BullfrogInsurer>())
			.ShouldBe(new QuoteReceived(request.RoundId, "Bullfrog", "BF1", 161.19m, 300));

		var sent = External.RequestTo(FakeExternalServices.BULLFROG_QUOTE);
		sent.Authorization.ShouldBe("Bearer bullfrog-demo-token");
		var body = XElement.Parse(sent.Body);
		body.Element("Proposer")!.Element("DateOfBirth")!.Value.ShouldBe("15/06/1985");
		body.Element("Proposer")!.Element("LicenceCode")!.Value.ShouldBe("F");
		body.Element("Vehicle")!.Element("CC")!.Value.ShouldBe("1198");
		body.Element("Vehicle")!.Element("Value")!.Value.ShouldBe("2125");
		body.Element("Cover")!.Attribute("Code")!.Value.ShouldBe("C");
	}

	[Fact]
	public async Task Capybara_gets_months_pence_and_an_oauth_token() {
		(await Ask<CapybaraInsurer>())
			.ShouldBe(new QuoteReceived(request.RoundId, "Capybara", "cq_1", 218.58m, 200));

		External.RequestTo(FakeExternalServices.CAPYBARA_TOKEN).Body
			.ShouldBe(
				"grant_type=client_credentials&client_id=cardinal&client_secret=capybara-demo-secret"
			);
		var sent = External.RequestTo(FakeExternalServices.CAPYBARA_QUOTE);
		sent.Authorization.ShouldBe("Bearer capybara-token");
		var body = JsonDocument.Parse(sent.Body).RootElement;
		body.GetProperty("policyholder").GetProperty("licence_held_months").GetInt32().ShouldBe(180);
		body.GetProperty("policyholder").GetProperty("licence_kind").GetString().ShouldBe("uk_full");
		body.GetProperty("vehicle").GetProperty("engine_capacity_cc").GetInt32().ShouldBe(1198);
		body.GetProperty("vehicle").GetProperty("value_minor").GetInt64().ShouldBe(212_500);
		body.GetProperty("cover").GetProperty("level").GetInt32().ShouldBe(1);
	}

	[Theory]
	[InlineData(FuelType.Petrol, "PETROL", "P", "petrol")]
	[InlineData(FuelType.Diesel, "DIESEL", "D", "diesel")]
	[InlineData(FuelType.Electric, "ELECTRIC", "E", "electric")]
	[InlineData(FuelType.Hybrid, "HYBRID", "H", "hybrid")]
	[InlineData(FuelType.Other, "OTHER", "O", "other")]
	public async Task Each_insurer_has_its_own_fuel_codes(
		FuelType fuel,
		string aardvark,
		string bullfrog,
		string capybara
	) {
		var car = request.Car with { FuelType = fuel, EngineSizeInCc = null };
		await Ask<AardvarkInsurer>(request with { Car = car });
		await Ask<BullfrogInsurer>(request with { Car = car });
		await Ask<CapybaraInsurer>(request with { Car = car });

		var sent = External.RequestTo(FakeExternalServices.AARDVARK_QUOTE).Body;
		var json = JsonDocument.Parse(sent).RootElement.GetProperty("vehicle");
		json.GetProperty("fuelType").GetString().ShouldBe(aardvark);
		json.GetProperty("engineSizeLitres").GetDecimal().ShouldBe(0);
		var xml = XElement.Parse(External.RequestTo(FakeExternalServices.BULLFROG_QUOTE).Body)
			.Element("Vehicle")!;
		xml.Element("Fuel")!.Value.ShouldBe(bullfrog);
		xml.Element("CC")!.Value.ShouldBe("0");
		sent = External.RequestTo(FakeExternalServices.CAPYBARA_QUOTE).Body;
		json = JsonDocument.Parse(sent).RootElement.GetProperty("vehicle");
		json.GetProperty("fuel").GetString().ShouldBe(capybara);
		json.GetProperty("engine_capacity_cc").GetInt32().ShouldBe(0);
	}

	[Fact]
	public async Task Aardvark_says_no_with_a_422() {
		External.Post(FakeExternalServices.AARDVARK_QUOTE,
			"""
			{
				"quoteId": "AQ-1", "status": "DECLINED",
				"declineCode": "PROVISIONAL_LICENCE", "declineReason": "No provisional licences."
			}
			""",
			HttpStatusCode.UnprocessableEntity);

		(await Ask<AardvarkInsurer>())
			.ShouldBe(new QuoteDeclined(request.RoundId, "Aardvark", "No provisional licences."));
	}

	[Fact]
	public async Task Bullfrog_says_no_with_a_200() {
		External.Get(FakeExternalServices.BULLFROG_POLL,
			"""
			<Response Status="DECLINED">
				<Reference>BF1</Reference>
				<DeclineCode>D01</DeclineCode>
				<DeclineReason>Under 21.</DeclineReason>
			</Response>
			""");

		(await Ask<BullfrogInsurer>())
			.ShouldBe(new QuoteDeclined(request.RoundId, "Bullfrog", "Under 21."));
	}

	[Fact]
	public async Task Capybara_says_no_with_a_201() {
		External.Post(FakeExternalServices.CAPYBARA_QUOTE,
			"""
			{
				"data": {
					"id": "cq_1", "state": "declined",
					"decline": { "code": "too_young", "message": "Too young." }
				},
				"errors": []
			}
			""",
			HttpStatusCode.Created);

		(await Ask<CapybaraInsurer>())
			.ShouldBe(new QuoteDeclined(request.RoundId, "Capybara", "Too young."));
	}

	[Fact]
	public async Task Bullfrog_is_asked_again_until_its_quote_is_ready() {
		External.GetInTurn(FakeExternalServices.BULLFROG_POLL,
			"""<Response Status="PENDING"><Reference>BF1</Reference></Response>""",
			"""
			<Response Status="QUOTED">
				<Reference>BF1</Reference>
				<PremiumPence>16119</PremiumPence>
				<ExcessPence>30000</ExcessPence>
			</Response>
			""");

		(await Ask<BullfrogInsurer>()).ShouldBeOfType<QuoteReceived>();

		External.Requests.Count(sent => sent.Url == FakeExternalServices.BULLFROG_POLL).ShouldBe(2);
	}

	[Fact]
	public async Task An_insurer_that_never_answers_is_a_failure() {
		// Bullfrog's errors come back as 200 OK.
		External.Post(
			FakeExternalServices.BULLFROG_QUOTE,
			"""<Response Status="ERROR"><Error Code="E102">Bad date.</Error></Response>"""
		);

		await Should.ThrowAsync<InvalidOperationException>(Ask<BullfrogInsurer>);

		Bus.Messages.ShouldBeEmpty();
	}

	[Fact]
	public async Task Each_insurer_activates_a_policy_in_its_own_way() {
		(await Activate<AardvarkInsurer>("Aardvark", "AQ-1"))
			.ShouldBe(new PolicyActivated(request.RoundId, "AP-1"));
		(await Activate<BullfrogInsurer>("Bullfrog", "BF1"))
			.ShouldBe(new PolicyActivated(request.RoundId, "BFP1"));
		(await Activate<CapybaraInsurer>("Capybara", "cq_1"))
			.ShouldBe(new PolicyActivated(request.RoundId, "cp_1"));

		string[] urls = [
			FakeExternalServices.AARDVARK_ACTIVATE,
			FakeExternalServices.BULLFROG_BIND,
			FakeExternalServices.CAPYBARA_POLICY
		];
		urls.ShouldAllBe(url => External.RequestTo(url).Body.Contains("pay_1"));
	}

	[Fact]
	public async Task If_a_policy_cant_be_activated_the_message_fails() {
		External.Post(FakeExternalServices.AARDVARK_ACTIVATE, "", HttpStatusCode.InternalServerError);

		await Should.ThrowAsync<HttpRequestException>(
			() => Activate<AardvarkInsurer>("Aardvark", "AQ-1")
		);

		Bus.Messages.ShouldBeEmpty();
	}

	[Fact]
	public async Task Somebody_elses_policy_is_ignored() {
		await Create<PolicyPaidForHandler>(Create<AardvarkInsurer>())
			.Handle(PolicyPaidFor("Bullfrog", "BF1"), new TestableMessageHandlerContext());

		External.Requests.ShouldBeEmpty();
	}

	[Fact]
	public async Task If_the_last_try_to_activate_a_policy_fails_we_say_so() {
		External.Post(FakeExternalServices.AARDVARK_ACTIVATE, "", HttpStatusCode.InternalServerError);
		IsLastTry = true;

		(await Activate<AardvarkInsurer>("Aardvark", "AQ-1"))
			.ShouldBe(new PolicyActivationFailed(request.RoundId));
	}

	[Fact]
	public async Task If_the_last_try_to_get_a_quote_fails_we_say_so() {
		External.Post(
			FakeExternalServices.AARDVARK_QUOTE,
			"",
			HttpStatusCode.InternalServerError
		);
		IsLastTry = true;

		(await Ask<AardvarkInsurer>()).ShouldBe(new QuoteFailed(request.RoundId, "Aardvark"));
	}

	[Fact]
	public async Task While_the_circuit_is_open_we_say_so_at_once() {
		var breaker = Create<CircuitBreaker>();
		for (var i = 0; i < 3; i++) {
			await Should.ThrowAsync<InvalidOperationException>(
				() => breaker.RunAsync<int>(() => throw new InvalidOperationException("On purpose."))
			);
		}

		(await Handle<QuoteRequestedHandler, QuoteRequested>(
			request,
			Create<AardvarkInsurer>(),
			breaker
		))
			.ShouldBe(new QuoteFailed(request.RoundId, "Aardvark"));

		External.Requests.ShouldBeEmpty();
	}

	private PolicyPaidFor PolicyPaidFor(string insurer, string reference)
		=> new(request.RoundId, insurer, reference, "pay_1");

	private async Task<object> Activate<T>(string insurer, string reference) where T : IInsurer {
		Bus.Messages.Clear();
		return await Handle<PolicyPaidForHandler, PolicyPaidFor>(
			PolicyPaidFor(insurer, reference),
			Create<T>()
		);
	}

	private Task<object> Ask<T>() where T : IInsurer => Ask<T>(request);

	private async Task<object> Ask<T>(QuoteRequested message) where T : IInsurer {
		Bus.Messages.Clear();
		return await Handle<QuoteRequestedHandler, QuoteRequested>(message, Create<T>());
	}
}