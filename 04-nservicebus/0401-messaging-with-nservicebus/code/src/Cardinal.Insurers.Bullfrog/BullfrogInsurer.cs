using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Xml.Linq;
using Cardinal.Insurers.Common;
using Cardinal.Messages;

namespace Cardinal.Insurers.Bullfrog;

/// <summary>
/// XML, a bearer token, and pence. Takes a few seconds, so we have to keep asking.
/// </summary>
public class BullfrogInsurer(IHttpClientFactory http, IConfiguration configuration) : IInsurer {
	public string Name => "Bullfrog";

	public async Task<InsurerQuote> GetQuoteAsync(QuoteRequested request, CancellationToken cancel) {
		var xml = new XElement("QuoteRequest",
			new XElement("Proposer",
				new XElement("Title", request.Driver.Title),
				new XElement("Forename", request.Driver.FirstName),
				new XElement("Surname", request.Driver.LastName),
				new XElement(
					"DateOfBirth",
					request.Driver.DateOfBirth.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
				),
				new XElement("LicenceCode", request.Driver.LicenceType switch {
					LicenceType.FullUk => "F",
					LicenceType.FullUkAutomatic => "A",
					LicenceType.ProvisionalUk => "P",
					LicenceType.FullEu => "E",
					LicenceType.FullEuropean => "X",
					_ => "I"
				}),
				new XElement("LicenceYears", request.Driver.LicenceYears),
				new XElement("NCD", request.Cover.NoClaimsYears)
			),
			new XElement("Vehicle",
				new XElement("RegNo", request.Car.Registration),
				new XElement("Make", request.Car.Make),
				new XElement("Model", request.Car.Model),
				new XElement("Year", request.Car.YearOfManufacture),
				new XElement("CC", request.Car.EngineSizeInCc ?? 0),
				new XElement("Fuel", request.Car.FuelType switch {
					FuelType.Petrol => "P",
					FuelType.Diesel => "D",
					FuelType.Electric => "E",
					FuelType.Hybrid => "H",
					_ => "O"
				}),
				new XElement("Value", request.Car.Value)
			),
			new XElement("Cover",
				new XAttribute("Code", request.Cover.CoverType switch {
					CoverType.Comprehensive => "C",
					CoverType.ThirdPartyFireAndTheft => "TPFT",
					_ => "TPO"
				}),
				new XAttribute(
					"StartDate",
					request.Cover.StartDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
				)
			)
		);

		using var client = http.CreateClient();
		var url = $"{configuration["Bullfrog:Url"]}/quotes";
		using var response = await client.SendAsync(new HttpRequestMessage(HttpMethod.Post, url) {
			Headers = { Authorization = Token },
			Content = new StringContent(xml.ToString(), Encoding.UTF8, "application/xml")
		}, cancel);
		response.EnsureSuccessStatusCode();
		await using var stream = await response.Content.ReadAsStreamAsync(cancel);
		var reply = (await XDocument.LoadAsync(stream, LoadOptions.None, cancel)).Root!;
		// Bullfrog's errors come back as 200 OK.
		if (reply.Attribute("Status")?.Value == "ERROR") throw new InvalidOperationException(
			$"Bullfrog: {reply.Element("Error")?.Value}"
		);
		var reference = reply.Element("Reference")!.Value;

		// Bullfrog takes a few seconds to work out a price, so keep asking until it's ready.
		while (true) {
			var pollUrl = $"{configuration["Bullfrog:Url"]}/quotes/{reference}";
			using var poll = await client.SendAsync(new HttpRequestMessage(HttpMethod.Get, pollUrl) {
				Headers = { Authorization = Token }
			}, cancel);
			poll.EnsureSuccessStatusCode();
			await using var pollStream = await poll.Content.ReadAsStreamAsync(cancel);
			reply = (await XDocument.LoadAsync(pollStream, LoadOptions.None, cancel)).Root!;
			if (reply.Attribute("Status")?.Value == "ERROR") throw new InvalidOperationException(
				$"Bullfrog: {reply.Element("Error")?.Value}"
			);
			if (reply.Attribute("Status")?.Value != "PENDING") break;
			await Task.Delay(TimeSpan.FromSeconds(1), cancel);
		}

		return new(
			reference,
			(decimal?) reply.Element("PremiumPence") / 100,
			(decimal?) reply.Element("ExcessPence") / 100,
			reply.Element("DeclineReason")?.Value
		);
	}

	public async Task<string> ActivateAsync(PolicyPaidFor policy, CancellationToken cancel) {
		var xml = new XElement(
			"BindRequest",
			new XElement("PaymentReference", policy.PaymentReference)
		);
		using var client = http.CreateClient();
		var url = $"{configuration["Bullfrog:Url"]}/quotes/{policy.QuoteReference}/bind";
		using var response = await client.SendAsync(new HttpRequestMessage(HttpMethod.Post, url) {
			Headers = { Authorization = Token },
			Content = new StringContent(xml.ToString(), Encoding.UTF8, "application/xml")
		}, cancel);
		response.EnsureSuccessStatusCode();
		await using var stream = await response.Content.ReadAsStreamAsync(cancel);
		var reply = (await XDocument.LoadAsync(stream, LoadOptions.None, cancel)).Root!;
		// Bullfrog's errors come back as 200 OK.
		if (reply.Attribute("Status")?.Value == "ERROR") throw new InvalidOperationException(
			$"Bullfrog: {reply.Element("Error")?.Value}"
		);
		return reply.Element("PolicyNumber")!.Value;
	}

	private AuthenticationHeaderValue Token => new("Bearer", configuration["Bullfrog:Token"]);
}