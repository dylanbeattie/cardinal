using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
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
	Channel<VehicleLookupRequest> lookups
) : Controller {

	private static readonly JsonSerializerOptions snakeCase = new(JsonSerializerDefaults.Web) {
		PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
	};

	[HttpGet]
	public IActionResult Vehicle(Guid id) {
		var request = db.QuoteRequests.Find(id);
		if (request is null) return NotFound();
		return request.VehicleLookupStatus switch {
			VehicleLookupStatus.Pending => View("VehicleLookingUp", request),
			VehicleLookupStatus.InvalidRegistration => View("VehicleNotRecognised", request),
			VehicleLookupStatus.Failed => View("VehicleUnavailable", request),
			_ => View(new VehicleForm { EmailAddress = request.EmailAddress, Vehicle = request })
		};
	}

	/// <summary>For the script on the "Finding your car" page.</summary>
	[HttpGet]
	public IActionResult Status(Guid id) {
		var request = db.QuoteRequests.Find(id);
		if (request is null) return NotFound();
		return Json(new { Status = request.VehicleLookupStatus.ToString() });
	}

	/// <summary>Looks up the car again, after a lookup that failed.</summary>
	[HttpPost]
	public IActionResult Lookup(Guid id) {
		var request = db.QuoteRequests.Find(id);
		if (request is null) return NotFound();
		if (request.VehicleLookupStatus == VehicleLookupStatus.Failed) {
			request.VehicleLookupStatus = VehicleLookupStatus.Pending;
			db.SaveChanges();
			lookups.Writer.TryWrite(new(id));
		}
		return RedirectToAction(nameof(Vehicle), new { id });
	}

	[HttpPost]
	public IActionResult Vehicle(Guid id, VehicleForm form) {
		var request = db.QuoteRequests.Find(id);
		if (request is null) return NotFound();
		var found = request.VehicleLookupStatus == VehicleLookupStatus.Found;
		if (!found) return RedirectToAction(nameof(Vehicle), new { id });
		if (!ModelState.IsValid) {
			form.Vehicle = request;
			return View(form);
		}

		using var client = http.CreateClient();
		var url = $"{configuration["VehicleValuation:Url"]}/v1/valuations";
		using var response = client.Send(new HttpRequestMessage(HttpMethod.Post, url) {
			Content = JsonContent.Create(new {
				request.Registration,
				request.Make,
				request.Model,
				request.YearOfManufacture,
				request.FuelType,
				EngineSize = request.EngineSizeInCc
			})
		});
		response.EnsureSuccessStatusCode();
		var valuation = JsonSerializer.Deserialize<ValuationReply>(
			response.Content.ReadAsStream(),
			JsonSerializerOptions.Web
		)!;

		request.EmailAddress = form.EmailAddress;
		request.EstimatedValue = valuation.EstimatedValue;
		db.SaveChanges();
		return RedirectToAction(nameof(Value), new { id });
	}

	[HttpGet]
	public IActionResult Value(Guid id) {
		var request = db.QuoteRequests.Find(id);
		if (request is null) return NotFound();
		return View(new ValueForm {
			Value = request.Value ?? request.EstimatedValue,
			Vehicle = request
		});
	}

	[HttpPost]
	public IActionResult Value(Guid id, ValueForm form) {
		var request = db.QuoteRequests.Find(id);
		if (request is null) return NotFound();
		if (!ModelState.IsValid) {
			form.Vehicle = request;
			return View(form);
		}

		request.Value = form.Value;
		db.SaveChanges();
		return RedirectToAction(nameof(Driver), new { id });
	}

	[HttpGet]
	public IActionResult Driver(Guid id) {
		var request = db.QuoteRequests.Find(id);
		if (request is null) return NotFound();
		return View(new DriverForm {
			Title = request.Title,
			FirstName = request.FirstName,
			LastName = request.LastName,
			DateOfBirth = request.DateOfBirth,
			LicenceType = request.LicenceType,
			LicenceYears = request.LicenceYears
		});
	}

	[HttpPost]
	public IActionResult Driver(Guid id, DriverForm form) {
		var request = db.QuoteRequests.Find(id);
		if (request is null) return NotFound();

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

		request.Title = form.Title;
		request.FirstName = form.FirstName;
		request.LastName = form.LastName;
		request.DateOfBirth = form.DateOfBirth;
		request.LicenceType = form.LicenceType;
		request.LicenceYears = form.LicenceYears;
		db.SaveChanges();
		return RedirectToAction(nameof(Cover), new { id });
	}

	[HttpGet]
	public IActionResult Cover(Guid id) {
		var request = db.QuoteRequests.Find(id);
		if (request is null) return NotFound();
		return View(new CoverForm {
			CoverType = request.CoverType ?? CoverType.Comprehensive,
			NoClaimsYears = request.NoClaimsYears,
			StartDate = request.StartDate ?? DateOnly.FromDateTime(DateTime.Today).AddDays(1)
		});
	}

	[HttpPost]
	public IActionResult Cover(Guid id, CoverForm form) {
		var request = db.QuoteRequests.Find(id);
		if (request is null) return NotFound();

		var today = DateOnly.FromDateTime(DateTime.Today);
		if (form.StartDate < today || form.StartDate > today.AddDays(60)) {
			ModelState.AddModelError(
				nameof(form.StartDate),
				"Your cover must start in the next 60 days."
			);
		}
		if (!ModelState.IsValid) return View(form);

		request.CoverType = form.CoverType;
		request.NoClaimsYears = form.NoClaimsYears;
		request.StartDate = form.StartDate;
		db.SaveChanges();

		// Ask each insurer in turn, while the customer waits.
		var quotes = new List<Quote> {
			GetAardvarkQuote(request),
			GetBullfrogQuote(request),
			GetCapybaraQuote(request)
		};
		db.Quotes.AddRange(quotes);
		db.SaveChanges();

		var body = new StringBuilder();
		body.AppendLine($"Dear {request.Title} {request.LastName},");
		body.AppendLine();
		body.AppendLine(
			$"Here are your quotes to insure your {request.Make} {request.Model}, {request.Registration}:"
		);
		body.AppendLine();
		foreach (var quote in quotes.OrderBy(quote => quote.AnnualPremium ?? Decimal.MaxValue)) {
			body.AppendLine(quote.AnnualPremium is null
				? $"* {quote.Insurer}: no quote. {quote.DeclineReason}"
				: $"* {quote.Insurer}: £{quote.AnnualPremium:N2} a year");
		}
		body.AppendLine();
		var link = Url.Action(nameof(Quotes), "Quote", new { id }, Request.Scheme);
		body.AppendLine($"To buy one of these policies, visit {link}");
		mail.Send(request.EmailAddress!, "Your car insurance quotes", body.ToString());

		return RedirectToAction(nameof(Quotes), new { id });
	}

	[HttpGet]
	public IActionResult Quotes(Guid id) {
		var request = db.QuoteRequests
			.Include(request => request.Quotes)
			.SingleOrDefault(request => request.Id == id);
		if (request is null) return NotFound();
		return View(request);
	}

	private Quote GetAardvarkQuote(QuoteRequest request) {
		var credentials = $"{configuration["Aardvark:Username"]}:{configuration["Aardvark:Password"]}";
		using var client = http.CreateClient();
		var url = $"{configuration["Aardvark:Url"]}/api/v1/quotes";
		using var response = client.Send(new HttpRequestMessage(HttpMethod.Post, url) {
			Headers = {
				Authorization = new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(credentials)))
			},
			Content = JsonContent.Create(new {
				Driver = new {
					request.Title,
					request.FirstName,
					request.LastName,
					request.DateOfBirth,
					LicenceType = request.LicenceType switch {
						LicenceType.FullUk => "FULL_UK",
						LicenceType.FullUkAutomatic => "FULL_UK_AUTOMATIC",
						LicenceType.ProvisionalUk => "PROVISIONAL_UK",
						LicenceType.FullEu => "FULL_EU",
						LicenceType.FullEuropean => "FULL_EUROPEAN",
						_ => "FULL_INTERNATIONAL"
					},
					LicenceHeldYears = request.LicenceYears,
					NoClaimsBonusYears = request.NoClaimsYears
				},
				Vehicle = new {
					request.Registration,
					request.Make,
					request.Model,
					request.YearOfManufacture,
					// Aardvark wants litres, to one decimal place.
					EngineSizeLitres = Math.Round((request.EngineSizeInCc ?? 0) / 1000m, 1),
					FuelType = request.FuelType switch {
						FuelType.Petrol => "PETROL",
						FuelType.Diesel => "DIESEL",
						FuelType.Electric => "ELECTRIC",
						FuelType.Hybrid => "HYBRID",
						_ => "OTHER"
					},
					request.Value
				},
				Cover = new {
					Type = request.CoverType switch {
						CoverType.Comprehensive => "COMPREHENSIVE",
						CoverType.ThirdPartyFireAndTheft => "THIRD_PARTY_FIRE_AND_THEFT",
						_ => "THIRD_PARTY_ONLY"
					},
					request.StartDate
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
			QuoteRequestId = request.Id,
			Insurer = "Aardvark",
			Reference = reply.QuoteId,
			AnnualPremium = reply.AnnualPremium,
			Excess = reply.CompulsoryExcess,
			DeclineReason = reply.DeclineReason
		};
	}

	private Quote GetBullfrogQuote(QuoteRequest request) {
		var authorization = new AuthenticationHeaderValue("Bearer", configuration["Bullfrog:Token"]);
		var xml = new XElement("QuoteRequest",
			new XElement("Proposer",
				new XElement("Title", request.Title),
				new XElement("Forename", request.FirstName),
				new XElement("Surname", request.LastName),
				new XElement(
					"DateOfBirth",
					request.DateOfBirth!.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
				),
				new XElement("LicenceCode", request.LicenceType switch {
					LicenceType.FullUk => "F",
					LicenceType.FullUkAutomatic => "A",
					LicenceType.ProvisionalUk => "P",
					LicenceType.FullEu => "E",
					LicenceType.FullEuropean => "X",
					_ => "I"
				}),
				new XElement("LicenceYears", request.LicenceYears),
				new XElement("NCD", request.NoClaimsYears)
			),
			new XElement("Vehicle",
				new XElement("RegNo", request.Registration),
				new XElement("Make", request.Make),
				new XElement("Model", request.Model),
				new XElement("Year", request.YearOfManufacture),
				new XElement("CC", request.EngineSizeInCc ?? 0),
				new XElement("Fuel", request.FuelType switch {
					FuelType.Petrol => "P",
					FuelType.Diesel => "D",
					FuelType.Electric => "E",
					FuelType.Hybrid => "H",
					_ => "O"
				}),
				new XElement("Value", request.Value)
			),
			new XElement("Cover",
				new XAttribute("Code", request.CoverType switch {
					CoverType.Comprehensive => "C",
					CoverType.ThirdPartyFireAndTheft => "TPFT",
					_ => "TPO"
				}),
				new XAttribute(
					"StartDate",
					request.StartDate!.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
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
			QuoteRequestId = request.Id,
			Insurer = "Bullfrog",
			Reference = reference,
			AnnualPremium = (decimal?) reply.Element("PremiumPence") / 100,
			Excess = (decimal?) reply.Element("ExcessPence") / 100,
			DeclineReason = reply.Element("DeclineReason")?.Value
		};
	}

	private Quote GetCapybaraQuote(QuoteRequest request) {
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
					request.Title,
					GivenName = request.FirstName,
					FamilyName = request.LastName,
					BirthDate = request.DateOfBirth,
					LicenceKind = request.LicenceType switch {
						LicenceType.FullUk => "uk_full",
						LicenceType.FullUkAutomatic => "uk_full_automatic",
						LicenceType.ProvisionalUk => "uk_provisional",
						LicenceType.FullEu => "eu_full",
						LicenceType.FullEuropean => "european_full",
						_ => "international_full"
					},
					LicenceHeldMonths = request.LicenceYears * 12,
					request.NoClaimsYears
				},
				Vehicle = new {
					RegistrationMark = request.Registration,
					request.Make,
					request.Model,
					request.YearOfManufacture,
					EngineCapacityCc = request.EngineSizeInCc ?? 0,
					Fuel = request.FuelType switch {
						FuelType.Petrol => "petrol",
						FuelType.Diesel => "diesel",
						FuelType.Electric => "electric",
						FuelType.Hybrid => "hybrid",
						_ => "other"
					},
					ValueMinor = request.Value * 100
				},
				Cover = new {
					Level = request.CoverType switch {
						CoverType.Comprehensive => 1,
						CoverType.ThirdPartyFireAndTheft => 2,
						_ => 3
					},
					StartsAt = request.StartDate!.Value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)
				}
			}, options: snakeCase)
		});
		response.EnsureSuccessStatusCode();
		var quotation = JsonSerializer.Deserialize<CapybaraReply<CapybaraQuotation>>(
			response.Content.ReadAsStream(),
			snakeCase
		)!.Data;

		return new() {
			QuoteRequestId = request.Id,
			Insurer = "Capybara",
			Reference = quotation.Id,
			AnnualPremium = quotation.Premium?.AmountMinor / 100m,
			Excess = quotation.Excess?.AmountMinor / 100m,
			DeclineReason = quotation.Decline?.Message
		};
	}
}