using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Cardinal.WebApp.Configuration;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Models;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Cardinal.WebApp.Controllers;

public class HomeController(
	CardinalDbContext db,
	IHttpClientFactory http,
	VehicleInformationSettings settings
) : Controller {
	[HttpGet]
	public IActionResult Index() => View(new RegistrationForm());

	[HttpPost]
	public IActionResult Index(RegistrationForm form) {
		if (!ModelState.IsValid) return View(form);

		var reply = GetVehicle(form.Registration!);
		if (reply is null) {
			ModelState.AddModelError(
				nameof(form.Registration),
				"We don't recognise that registration number. Check it, and try again."
			);
			return View(form);
		}

		var quoteRequest = new QuoteRequest();
		quoteRequest.UpdateFromVehicleReply(reply);
		db.QuoteRequests.Add(quoteRequest);
		db.SaveChanges();
		return RedirectToAction("Vehicle", "Quote", new { id = quoteRequest.Id });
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

	/// <summary>Returns null if the service says there's no such registration number.</summary>
	private VehicleReply? GetVehicle(string registration) {
		using var client = http.CreateClient();
		client.Timeout = TimeSpan.FromSeconds(10);
		var url = $"{settings.Url}"
			+ $"/v1/trade/vehicles/registration/{Uri.EscapeDataString(registration)}";
		using var response = client.Send(new HttpRequestMessage(HttpMethod.Get, url));
		if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound) return null;
		response.EnsureSuccessStatusCode();
		return JsonSerializer.Deserialize<VehicleReply>(
			response.Content.ReadAsStream(),
			JsonSerializerOptions.Web
		)!;
	}
}