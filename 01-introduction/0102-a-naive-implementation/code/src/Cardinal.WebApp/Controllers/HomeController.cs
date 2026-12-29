using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Models;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Cardinal.WebApp.Controllers;

public class HomeController(
	CardinalDbContext db,
	IHttpClientFactory http,
	IConfiguration configuration
) : Controller {
	[HttpGet]
	public IActionResult Index() => View(new RegistrationForm());

	[HttpPost]
	public IActionResult Index(RegistrationForm form) {
		if (!ModelState.IsValid) return View(form);

		using var client = http.CreateClient();
		client.Timeout = TimeSpan.FromSeconds(5);
		var registration = Uri.EscapeDataString(form.Registration!);
		var url = $"{configuration["VehicleInformation:Url"]}"
			+ $"/v1/trade/vehicles/registration/{registration}";
		using var response = client.Send(new HttpRequestMessage(HttpMethod.Get, url));
		if (response.StatusCode == HttpStatusCode.BadRequest) {
			ModelState.AddModelError(
				nameof(form.Registration),
				"We don't recognise that registration number. Check it, and try again."
			);
			return View(form);
		}
		response.EnsureSuccessStatusCode();
		var vehicle = JsonSerializer.Deserialize<VehicleReply>(
			response.Content.ReadAsStream(),
			JsonSerializerOptions.Web
		)!;

		var request = new QuoteRequest {
			Registration = vehicle.Registration,
			Make = vehicle.Make,
			Model = vehicle.Model,
			Colour = vehicle.PrimaryColour,
			FuelType = vehicle.FuelType switch {
				"Petrol" => FuelType.Petrol,
				"Diesel" => FuelType.Diesel,
				"Electric" => FuelType.Electric,
				"Hybrid Electric (Clean)" or "Electric Diesel" => FuelType.Hybrid,
				_ => FuelType.Other
			},
			BodyType = vehicle.BodyType,
			Transmission = vehicle.Transmission,
			YearOfManufacture = vehicle.ManufactureDate.Year,
			EngineSizeInCc = vehicle.EngineSize
		};
		db.QuoteRequests.Add(request);
		db.SaveChanges();
		return RedirectToAction("Vehicle", "Quote", new { id = request.Id });
	}

	[HttpGet]
	public IActionResult Privacy() => View();

	// A form that fails gets here as a POST, so this mustn't insist on a valid antiforgery token.
	[IgnoreAntiforgeryToken]
	[ResponseCache(NoStore = true)]
	public IActionResult Error(int statusCode = 500) {
		var exception = HttpContext.Features.Get<IExceptionHandlerFeature>()?.Error;
		return View(new ErrorViewModel(
			statusCode,
			Activity.Current?.Id ?? HttpContext.TraceIdentifier,
			exception
		));
	}
}