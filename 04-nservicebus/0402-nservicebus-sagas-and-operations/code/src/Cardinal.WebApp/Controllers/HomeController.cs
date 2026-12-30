using System.Diagnostics;
using Cardinal.Messages;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Handlers;
using Cardinal.WebApp.Messaging;
using Cardinal.WebApp.Models;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NServiceBus.TransactionalSession;

namespace Cardinal.WebApp.Controllers;

public class HomeController(
	CardinalDbContext db,
	IConfiguration configuration,
	ITransactionalSession session
) : Controller {
	[HttpGet]
	public IActionResult Index() => View(new RegistrationForm());

	[HttpPost]
	public async Task<IActionResult> Index(RegistrationForm form) {
		if (!ModelState.IsValid) return View(form);

		// Start a transaction. Until we commit it, nothing's saved, and nothing's sent.
		await session.Open(new SqlPersistenceOpenSessionOptions {
			// The default is two seconds, and customers are waiting.
			CommitDelayIncrement = TimeSpan.FromMilliseconds(500)
		});

		// Save our own changes in the same transaction.
		var sql = session.SynchronizedStorageSession.SqlPersistenceSession();
		db.Database.SetDbConnection(sql.Connection);
		db.Database.UseTransaction(sql.Transaction);

		var request = new QuoteRequest { Registration = form.Registration! };
		db.QuoteRequests.Add(request);
		await session.Send(new LookupVehicle(request.Id, request.Registration));
		var seconds = configuration.GetValue("Vehicles:DeadlineSeconds", 15);
		await session.Send(new StopWaitingForVehicle(request.Id), Deadline.In(seconds));
		await db.SaveChangesAsync();

		await session.Commit();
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