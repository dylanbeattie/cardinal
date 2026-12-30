using System.Diagnostics;
using Cardinal.WebApp.Background;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Models;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Cardinal.WebApp.Controllers;

public class HomeController(
	CardinalDbContext db,
	VehicleLookupQueue lookups
) : Controller {
	[HttpGet]
	public IActionResult Index() => View(new RegistrationForm());

	[HttpPost]
	public IActionResult Index(RegistrationForm form) {
		if (!ModelState.IsValid) return View(form);

		var quoteRequest = new QuoteRequest { Registration = form.Registration! };
		db.QuoteRequests.Add(quoteRequest);
		db.SaveChanges();
		lookups.Enqueue(new(quoteRequest.Id));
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
}