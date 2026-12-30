using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Cardinal.WebApp.Background;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Email;
using Cardinal.WebApp.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Cardinal.WebApp.Controllers;

[Route("quote/{id:guid}/[action]")]
public class QuoteController(
	CardinalDbContext db,
	IHttpClientFactory http,
	IConfiguration configuration,
	IMailSender mail,
	VehicleLookupQueue lookups
) : Controller {

	private static readonly JsonSerializerOptions snakeCase = new(JsonSerializerDefaults.Web) {
		PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
	};

	[HttpGet]
	public IActionResult Vehicle(Guid id) {
		var quoteRequest = db.QuoteRequests.Find(id);
		if (quoteRequest is null) return NotFound();
		return quoteRequest.VehicleLookupStatus switch {
			VehicleLookupStatus.Pending => View("VehicleLookingUp", quoteRequest),
			VehicleLookupStatus.InvalidRegistration => View("VehicleNotRecognised", quoteRequest),
			VehicleLookupStatus.Failed => View("VehicleUnavailable", quoteRequest),
			_ => View(new VehicleForm {
				EmailAddress = quoteRequest.EmailAddress,
				Vehicle = quoteRequest
			})
		};
	}

	/// <summary>For the script on the "Finding your car" page.</summary>
	[HttpGet]
	public IActionResult Status(Guid id) {
		var quoteRequest = db.QuoteRequests.Find(id);
		if (quoteRequest is null) return NotFound();
		return Json(new { Status = quoteRequest.VehicleLookupStatus.ToString() });
	}

	/// <summary>Looks up the car again, after a lookup that failed.</summary>
	[HttpPost]
	public IActionResult Lookup(Guid id) {
		var quoteRequest = db.QuoteRequests.Find(id);
		if (quoteRequest is null) return NotFound();
		if (quoteRequest.VehicleLookupStatus != VehicleLookupStatus.Failed)
			return RedirectToAction(nameof(Vehicle), new { id });
		quoteRequest.VehicleLookupStatus = VehicleLookupStatus.Pending;
		db.SaveChanges();
		lookups.Enqueue(new(id));
		return RedirectToAction(nameof(Vehicle), new { id });
	}

	[HttpPost]
	public IActionResult Vehicle(Guid id, VehicleForm form) {
		var quoteRequest = db.QuoteRequests.Find(id);
		if (quoteRequest is null) return NotFound();
		var found = quoteRequest.VehicleLookupStatus == VehicleLookupStatus.Found;
		if (!found) return RedirectToAction(nameof(Vehicle), new { id });
		if (!ModelState.IsValid) {
			form.Vehicle = quoteRequest;
			return View(form);
		}

		using var client = http.CreateClient();
		var url = $"{configuration["VehicleValuation:Url"]}/v1/valuations";
		using var response = client.Send(new HttpRequestMessage(HttpMethod.Post, url) {
			Content = JsonContent.Create(new {
				quoteRequest.Registration,
				quoteRequest.Make,
				quoteRequest.Model,
				quoteRequest.YearOfManufacture,
				quoteRequest.FuelType,
				EngineSize = quoteRequest.EngineSizeInCc
			})
		});
		response.EnsureSuccessStatusCode();
		var valuation = JsonSerializer.Deserialize<ValuationReply>(
			response.Content.ReadAsStream(),
			JsonSerializerOptions.Web
		)!;

		quoteRequest.EmailAddress = form.EmailAddress;
		quoteRequest.EstimatedValue = valuation.EstimatedValue;
		db.SaveChanges();
		return RedirectToAction(nameof(Value), new { id });
	}

	[HttpGet]
	public IActionResult Value(Guid id) {
		var quoteRequest = db.QuoteRequests.Find(id);
		if (quoteRequest is null) return NotFound();
		return View(new ValueForm {
			Value = quoteRequest.Value ?? quoteRequest.EstimatedValue,
			Vehicle = quoteRequest
		});
	}

	[HttpPost]
	public IActionResult Value(Guid id, ValueForm form) {
		var quoteRequest = db.QuoteRequests.Find(id);
		if (quoteRequest is null) return NotFound();
		if (!ModelState.IsValid) {
			form.Vehicle = quoteRequest;
			return View(form);
		}

		quoteRequest.Value = form.Value;
		db.SaveChanges();
		return RedirectToAction(nameof(Driver), new { id });
	}

	[HttpGet]
	public IActionResult Driver(Guid id) {
		var quoteRequest = db.QuoteRequests.Find(id);
		if (quoteRequest is null) return NotFound();
		return View(new DriverForm {
			Title = quoteRequest.Title,
			FirstName = quoteRequest.FirstName,
			LastName = quoteRequest.LastName,
			DateOfBirth = quoteRequest.DateOfBirth,
			LicenceType = quoteRequest.LicenceType,
			LicenceYears = quoteRequest.LicenceYears
		});
	}

	[HttpPost]
	public IActionResult Driver(Guid id, DriverForm form) {
		var quoteRequest = db.QuoteRequests.Find(id);
		if (quoteRequest is null) return NotFound();

		var today = DateOnly.FromDateTime(DateTime.Today);
		if (form.DateOfBirth > today.AddYears(-16)) ModelState.AddModelError(
			nameof(form.DateOfBirth),
			"You must be at least 16 years old."
		);
		if (form.DateOfBirth < today.AddYears(-120)) ModelState.AddModelError(
			nameof(form.DateOfBirth),
			"Check your date of birth."
		);
		if (!ModelState.IsValid) return View(form);

		quoteRequest.Title = form.Title;
		quoteRequest.FirstName = form.FirstName;
		quoteRequest.LastName = form.LastName;
		quoteRequest.DateOfBirth = form.DateOfBirth;
		quoteRequest.LicenceType = form.LicenceType;
		quoteRequest.LicenceYears = form.LicenceYears;
		db.SaveChanges();
		return RedirectToAction(nameof(Cover), new { id });
	}

	[HttpGet]
	public IActionResult Cover(Guid id) {
		var quoteRequest = db.QuoteRequests.Find(id);
		if (quoteRequest is null) return NotFound();
		return View(new CoverForm {
			CoverType = quoteRequest.CoverType ?? CoverType.Comprehensive,
			NoClaimsYears = quoteRequest.NoClaimsYears,
			StartDate = quoteRequest.StartDate ?? DateOnly.FromDateTime(DateTime.Today).AddDays(1)
		});
	}

	[HttpPost]
	public IActionResult Cover(Guid id, CoverForm form) {
		var quoteRequest = db.QuoteRequests.Find(id);
		if (quoteRequest is null) return NotFound();

		var today = DateOnly.FromDateTime(DateTime.Today);
		if (form.StartDate < today || form.StartDate > today.AddDays(60)) {
			ModelState.AddModelError(
				nameof(form.StartDate),
				"Your cover must start in the next 60 days."
			);
		}
		if (!ModelState.IsValid) return View(form);

		quoteRequest.CoverType = form.CoverType;
		quoteRequest.NoClaimsYears = form.NoClaimsYears;
		quoteRequest.StartDate = form.StartDate;
		db.SaveChanges();

		// Ask each insurer in turn, while the customer waits.
		var quotes = new List<Quote> {
			GetAardvarkQuote(quoteRequest),
			GetBullfrogQuote(quoteRequest),
			GetCapybaraQuote(quoteRequest)
		};
		db.Quotes.AddRange(quotes);
		db.SaveChanges();

		var body = new StringBuilder();
		body.AppendLine($"Dear {quoteRequest.Title} {quoteRequest.LastName},");
		body.AppendLine();
		body.AppendLine($"Here are your quotes to insure your {quoteRequest.Make}"
			+ $" {quoteRequest.Model}, {quoteRequest.Registration}:");
		body.AppendLine();
		foreach (var quote in quotes.OrderBy(quote => quote.AnnualPremium ?? Decimal.MaxValue)) {
			body.AppendLine(quote.AnnualPremium is null
				? $"* {quote.Insurer}: no quote. {quote.DeclineReason}"
				: $"* {quote.Insurer}: £{quote.AnnualPremium:N2} a year");
		}
		body.AppendLine();
		var link = Url.Action(nameof(Quotes), "Quote", new { id }, Request.Scheme);
		body.AppendLine($"To buy one of these policies, visit {link}");
		mail.Send(quoteRequest.EmailAddress!, "Your car insurance quotes", body.ToString());

		return RedirectToAction(nameof(Quotes), new { id });
	}

	[HttpGet]
	public IActionResult Quotes(Guid id) {
		var quoteRequest = db.QuoteRequests
			.Include(quoteRequest => quoteRequest.Quotes)
			.SingleOrDefault(quoteRequest => quoteRequest.Id == id);
		if (quoteRequest is null) return NotFound();
		return View(quoteRequest);
	}

	private Quote GetAardvarkQuote(QuoteRequest quoteRequest) {
		var credentials = $"{configuration["Aardvark:Username"]}:{configuration["Aardvark:Password"]}";
		using var client = http.CreateClient();
		var url = $"{configuration["Aardvark:Url"]}/api/v1/quotes";
		using var response = client.Send(new HttpRequestMessage(HttpMethod.Post, url) {
			Headers = {
				Authorization = new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(credentials)))
			},
			Content = JsonContent.Create(new {
				Driver = new {
					quoteRequest.Title,
					quoteRequest.FirstName,
					quoteRequest.LastName,
					quoteRequest.DateOfBirth,
					LicenceType = quoteRequest.LicenceType switch {
						LicenceType.FullUk => "FULL_UK",
						LicenceType.FullUkAutomatic => "FULL_UK_AUTOMATIC",
						LicenceType.ProvisionalUk => "PROVISIONAL_UK",
						LicenceType.FullEu => "FULL_EU",
						LicenceType.FullEuropean => "FULL_EUROPEAN",
						_ => "FULL_INTERNATIONAL"
					},
					LicenceHeldYears = quoteRequest.LicenceYears,
					NoClaimsBonusYears = quoteRequest.NoClaimsYears
				},
				Vehicle = new {
					quoteRequest.Registration,
					quoteRequest.Make,
					quoteRequest.Model,
					quoteRequest.YearOfManufacture,
					// Aardvark wants litres, to one decimal place.
					EngineSizeLitres = Math.Round((quoteRequest.EngineSizeInCc ?? 0) / 1000m, 1),
					FuelType = quoteRequest.FuelType switch {
						FuelType.Petrol => "PETROL",
						FuelType.Diesel => "DIESEL",
						FuelType.Electric => "ELECTRIC",
						FuelType.Hybrid => "HYBRID",
						_ => "OTHER"
					},
					quoteRequest.Value
				},
				Cover = new {
					Type = quoteRequest.CoverType switch {
						CoverType.Comprehensive => "COMPREHENSIVE",
						CoverType.ThirdPartyFireAndTheft => "THIRD_PARTY_FIRE_AND_THEFT",
						_ => "THIRD_PARTY_ONLY"
					},
					quoteRequest.StartDate
				}
			})
		});
		// 422 is how Aardvark says no. It's an answer, not an error.
		var declined = response.StatusCode == HttpStatusCode.UnprocessableEntity;
		if (!declined) response.EnsureSuccessStatusCode();
		var reply = JsonSerializer.Deserialize<AardvarkQuoteReply>(
			response.Content.ReadAsStream(),
			JsonSerializerOptions.Web
		)!;

		return new() {
			QuoteRequestId = quoteRequest.Id,
			Insurer = "Aardvark",
			Reference = reply.QuoteId,
			AnnualPremium = reply.AnnualPremium,
			Excess = reply.CompulsoryExcess,
			DeclineReason = reply.DeclineReason
		};
	}

	private Quote GetBullfrogQuote(QuoteRequest quoteRequest) {
		var authorization = new AuthenticationHeaderValue("Bearer", configuration["Bullfrog:Token"]);
		var xml = new XElement("QuoteRequest",
			new XElement("Proposer",
				new XElement("Title", quoteRequest.Title),
				new XElement("Forename", quoteRequest.FirstName),
				new XElement("Surname", quoteRequest.LastName),
				new XElement(
					"DateOfBirth",
					quoteRequest.DateOfBirth!.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
				),
				new XElement("LicenceCode", quoteRequest.LicenceType switch {
					LicenceType.FullUk => "F",
					LicenceType.FullUkAutomatic => "A",
					LicenceType.ProvisionalUk => "P",
					LicenceType.FullEu => "E",
					LicenceType.FullEuropean => "X",
					_ => "I"
				}),
				new XElement("LicenceYears", quoteRequest.LicenceYears),
				new XElement("NCD", quoteRequest.NoClaimsYears)
			),
			new XElement("Vehicle",
				new XElement("RegNo", quoteRequest.Registration),
				new XElement("Make", quoteRequest.Make),
				new XElement("Model", quoteRequest.Model),
				new XElement("Year", quoteRequest.YearOfManufacture),
				new XElement("CC", quoteRequest.EngineSizeInCc ?? 0),
				new XElement("Fuel", quoteRequest.FuelType switch {
					FuelType.Petrol => "P",
					FuelType.Diesel => "D",
					FuelType.Electric => "E",
					FuelType.Hybrid => "H",
					_ => "O"
				}),
				new XElement("Value", quoteRequest.Value)
			),
			new XElement("Cover",
				new XAttribute("Code", quoteRequest.CoverType switch {
					CoverType.Comprehensive => "C",
					CoverType.ThirdPartyFireAndTheft => "TPFT",
					_ => "TPO"
				}),
				new XAttribute(
					"StartDate",
					quoteRequest.StartDate!.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
				)
			)
		);

		using var client = http.CreateClient();
		var url = $"{configuration["Bullfrog:Url"]}/quotes";
		using var response = client.Send(new HttpRequestMessage(HttpMethod.Post, url) {
			Headers = { Authorization = authorization },
			Content = new StringContent(xml.ToString(), Encoding.UTF8, "application/xml")
		});
		response.EnsureSuccessStatusCode();
		var reply = XDocument.Load(response.Content.ReadAsStream()).Root!;
		// Bullfrog's errors come back as 200 OK.
		if (reply.Attribute("Status")?.Value == "ERROR") throw new InvalidOperationException(
			$"Bullfrog: {reply.Element("Error")?.Value}"
		);
		var reference = reply.Element("Reference")!.Value;

		// Bullfrog takes a few seconds to work out a price, so keep asking until it's ready.
		while (true) {
			var pollUrl = $"{configuration["Bullfrog:Url"]}/quotes/{reference}";
			using var poll = client.Send(new HttpRequestMessage(HttpMethod.Get, pollUrl) {
				Headers = { Authorization = authorization }
			});
			poll.EnsureSuccessStatusCode();
			reply = XDocument.Load(poll.Content.ReadAsStream()).Root!;
			if (reply.Attribute("Status")?.Value == "ERROR") throw new InvalidOperationException(
				$"Bullfrog: {reply.Element("Error")?.Value}"
			);
			if (reply.Attribute("Status")?.Value != "PENDING") break;
			Thread.Sleep(TimeSpan.FromSeconds(1));
		}

		return new() {
			QuoteRequestId = quoteRequest.Id,
			Insurer = "Bullfrog",
			Reference = reference,
			AnnualPremium = (decimal?) reply.Element("PremiumPence") / 100,
			Excess = (decimal?) reply.Element("ExcessPence") / 100,
			DeclineReason = reply.Element("DeclineReason")?.Value
		};
	}

	private Quote GetCapybaraQuote(QuoteRequest quoteRequest) {
		using var client = http.CreateClient();
		var tokenUrl = $"{configuration["Capybara:Url"]}/oauth/token";
		using var tokenResponse = client.Send(new HttpRequestMessage(HttpMethod.Post, tokenUrl) {
			Content = new FormUrlEncodedContent([
				new("grant_type", "client_credentials"),
				new("client_id", configuration["Capybara:ClientId"]),
				new("client_secret", configuration["Capybara:ClientSecret"])
			])
		});
		tokenResponse.EnsureSuccessStatusCode();
		var token = JsonSerializer.Deserialize<CapybaraTokenReply>(
			tokenResponse.Content.ReadAsStream(),
			snakeCase
		)!;

		var url = $"{configuration["Capybara:Url"]}/v2/quotations";
		using var response = client.Send(new HttpRequestMessage(HttpMethod.Post, url) {
			Headers = { Authorization = new("Bearer", token.AccessToken) },
			Content = JsonContent.Create(new {
				Policyholder = new {
					quoteRequest.Title,
					GivenName = quoteRequest.FirstName,
					FamilyName = quoteRequest.LastName,
					BirthDate = quoteRequest.DateOfBirth,
					LicenceKind = quoteRequest.LicenceType switch {
						LicenceType.FullUk => "uk_full",
						LicenceType.FullUkAutomatic => "uk_full_automatic",
						LicenceType.ProvisionalUk => "uk_provisional",
						LicenceType.FullEu => "eu_full",
						LicenceType.FullEuropean => "european_full",
						_ => "international_full"
					},
					LicenceHeldMonths = quoteRequest.LicenceYears * 12,
					quoteRequest.NoClaimsYears
				},
				Vehicle = new {
					RegistrationMark = quoteRequest.Registration,
					quoteRequest.Make,
					quoteRequest.Model,
					quoteRequest.YearOfManufacture,
					EngineCapacityCc = quoteRequest.EngineSizeInCc ?? 0,
					Fuel = quoteRequest.FuelType switch {
						FuelType.Petrol => "petrol",
						FuelType.Diesel => "diesel",
						FuelType.Electric => "electric",
						FuelType.Hybrid => "hybrid",
						_ => "other"
					},
					ValueMinor = quoteRequest.Value * 100
				},
				Cover = new {
					Level = quoteRequest.CoverType switch {
						CoverType.Comprehensive => 1,
						CoverType.ThirdPartyFireAndTheft => 2,
						_ => 3
					},
					StartsAt = quoteRequest.StartDate!.Value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)
				}
			}, options: snakeCase)
		});
		response.EnsureSuccessStatusCode();
		var quotation = JsonSerializer.Deserialize<CapybaraReply<CapybaraQuotation>>(
			response.Content.ReadAsStream(),
			snakeCase
		)!.Data;

		return new() {
			QuoteRequestId = quoteRequest.Id,
			Insurer = "Capybara",
			Reference = quotation.Id,
			AnnualPremium = quotation.Premium?.AmountMinor / 100m,
			Excess = quotation.Excess?.AmountMinor / 100m,
			DeclineReason = quotation.Decline?.Message
		};
	}
}