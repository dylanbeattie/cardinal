using System.Net;
using System.Net.Http.Headers;
using System.Xml.Linq;
using Cardinal.Simulators.Bullfrog;
using static Cardinal.ExternalServices.Tests.HttpExtensions;

namespace Cardinal.ExternalServices.Tests.Insurers;

public class BullfrogTests {
	private static readonly AuthenticationHeaderValue token = new("Bearer", "bullfrog-demo-token");

	private static Task<ServiceHost> StartAsync() => ServiceHost.StartAsync(b => b.AddBullfrog(), a => a.MapBullfrog());

	public static string Request(string dateOfBirth = "15/06/1985", string cc = "1598", string cover = "C", string startDate = "01/01/2027") => $"""
		<QuoteRequest>
			<Proposer>
				<Title>Ms</Title><Forename>Alex</Forename><Surname>Example</Surname>
				<DateOfBirth>{dateOfBirth}</DateOfBirth><LicenceCode>F</LicenceCode><LicenceYears>15</LicenceYears><NCD>5</NCD>
			</Proposer>
			<Vehicle>
				<RegNo>AB12 CDE</RegNo><Make>FORD</Make><Model>FOCUS</Model><Year>2018</Year>
				<CC>{cc}</CC><Fuel>P</Fuel><Value>8000</Value>
			</Vehicle>
			<Cover Code="{cover}" StartDate="{startDate}" />
		</QuoteRequest>
		""";

	private static async Task<XElement> XmlAsync(HttpResponseMessage response)
		=> XElement.Parse(await response.Content.ReadAsStringAsync(Cancel));

	private static Task<HttpResponseMessage> QuoteAsync(ServiceHost host, string body)
		=> host.Client.SendAsync(HttpMethod.Post, "/quotes", Xml(body), token);

	private static async Task<XElement> GetAsync(ServiceHost host, string reference)
		=> await XmlAsync(await host.Client.SendAsync(HttpMethod.Get, $"/quotes/{reference}", authorization: token));

	private static async Task<XElement> BindAsync(ServiceHost host, string reference, string payment)
		=> await XmlAsync(await host.Client.SendAsync(HttpMethod.Post, $"/quotes/{reference}/bind",
			Xml($"<BindRequest><PaymentReference>{payment}</PaymentReference></BindRequest>"), token));

	[Fact]
	public async Task Requests_without_the_token_are_refused_with_an_xml_error() {
		await using var host = await StartAsync();
		var response = await host.Client.SendAsync(HttpMethod.Post, "/quotes", Xml(Request()), new AuthenticationHeaderValue("Bearer", "wrong"));
		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
		(await XmlAsync(response)).Element("Error")!.Attribute("Code")!.Value.ShouldBe(BullfrogCodes.UNAUTHORISED);
	}

	[Fact]
	public async Task A_quote_is_pending_at_first_then_ready() {
		await using var host = await StartAsync();
		var accepted = await QuoteAsync(host, Request());
		accepted.StatusCode.ShouldBe(HttpStatusCode.Accepted);
		var reference = (await XmlAsync(accepted)).Element("Reference")!.Value;
		accepted.Headers.Location!.OriginalString.ShouldBe($"/quotes/{reference}");

		(await GetAsync(host, reference)).Attribute("Status")!.Value.ShouldBe("PENDING");

		host.Time.Advance(TimeSpan.FromSeconds(3));
		var quote = await GetAsync(host, reference);
		quote.Attribute("Status")!.Value.ShouldBe("QUOTED");
		long.Parse(quote.Element("PremiumPence")!.Value).ShouldBeGreaterThan(15000);
		quote.Element("ValidUntil")!.Value.ShouldBe("29/12/2026");
	}

	[Theory]
	[InlineData("<QuoteRequest>", BullfrogCodes.MALFORMED_XML)]
	[InlineData("<QuoteRequest><Proposer /></QuoteRequest>", BullfrogCodes.MISSING_FIELD)]
	public async Task Bad_requests_get_an_http_200_with_an_error_code(string body, string code) {
		await using var host = await StartAsync();
		var response = await QuoteAsync(host, body);
		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		var xml = await XmlAsync(response);
		xml.Attribute("Status")!.Value.ShouldBe("ERROR");
		xml.Element("Error")!.Attribute("Code")!.Value.ShouldBe(code);
	}

	[Fact]
	public async Task Dates_must_be_day_month_year() {
		await using var host = await StartAsync();
		var xml = await XmlAsync(await QuoteAsync(host, Request(dateOfBirth: "1985-06-15")));
		var error = xml.Element("Error")!;
		error.Attribute("Code")!.Value.ShouldBe(BullfrogCodes.INVALID_VALUE);
		error.Value.ShouldContain("dd/MM/yyyy");
	}

	[Theory]
	[InlineData("15/06/2007", "1598", "D01")]
	[InlineData("15/06/1985", "3200", "D02")]
	public async Task Some_proposals_are_declined(string dateOfBirth, string cc, string code) {
		await using var host = await StartAsync();
		var reference = (await XmlAsync(await QuoteAsync(host, Request(dateOfBirth: dateOfBirth, cc: cc)))).Element("Reference")!.Value;
		host.Time.Advance(TimeSpan.FromSeconds(3));
		var quote = await GetAsync(host, reference);
		quote.Attribute("Status")!.Value.ShouldBe("DECLINED");
		quote.Element("DeclineCode")!.Value.ShouldBe(code);
	}

	[Fact]
	public async Task A_quote_can_be_bound_once_it_is_ready() {
		await using var host = await StartAsync();
		var reference = (await XmlAsync(await QuoteAsync(host, Request()))).Element("Reference")!.Value;

		(await BindAsync(host, reference, "pay_1")).Element("Error")!.Attribute("Code")!.Value.ShouldBe(BullfrogCodes.QUOTE_NOT_READY);

		host.Time.Advance(TimeSpan.FromSeconds(3));
		var bound = await BindAsync(host, reference, "pay_1");
		bound.Attribute("Status")!.Value.ShouldBe("BOUND");
		bound.Element("StartDate")!.Value.ShouldBe("01/01/2027");
		var policyNumber = bound.Element("PolicyNumber")!.Value;

		(await BindAsync(host, reference, "pay_1")).Element("PolicyNumber")!.Value.ShouldBe(policyNumber);
		(await BindAsync(host, reference, "pay_2")).Element("Error")!.Attribute("Code")!.Value.ShouldBe(BullfrogCodes.ALREADY_BOUND);
		(await GetAsync(host, reference)).Attribute("Status")!.Value.ShouldBe("BOUND");
	}

	[Fact]
	public async Task Unknown_references_are_an_error() {
		await using var host = await StartAsync();
		(await GetAsync(host, "BFNOPE")).Element("Error")!.Attribute("Code")!.Value.ShouldBe(BullfrogCodes.UNKNOWN_REFERENCE);
	}

	[Theory]
	[InlineData("server-error", HttpStatusCode.InternalServerError, BullfrogCodes.SERVER_ERROR)]
	[InlineData("rate-limited", HttpStatusCode.TooManyRequests, BullfrogCodes.RATE_LIMITED)]
	[InlineData("explode", HttpStatusCode.BadRequest, BullfrogCodes.BAD_SIMULATION_HEADER)]
	public async Task Simulated_failures_are_in_bullfrogs_xml(string failure, HttpStatusCode status, string code) {
		await using var host = await StartAsync();
		var response = await host.Client.SendAsync(HttpMethod.Post, "/quotes", Xml(Request()), token, simulateFailure: failure);
		response.StatusCode.ShouldBe(status);
		response.Content.Headers.ContentType!.MediaType.ShouldBe("application/xml");
		var xml = await XmlAsync(response);
		xml.Attribute("Status")!.Value.ShouldBe("ERROR");
		xml.Element("Error")!.Attribute("Code")!.Value.ShouldBe(code);
	}
}
