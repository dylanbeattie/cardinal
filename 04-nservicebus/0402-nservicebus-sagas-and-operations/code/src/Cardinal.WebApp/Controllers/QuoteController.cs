using Cardinal.Messages;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Handlers;
using Cardinal.WebApp.Messaging;
using Cardinal.WebApp.Models;
using Cardinal.WebApp.Quotes;
using Cardinal.WebApp.Telemetry;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NServiceBus.TransactionalSession;

namespace Cardinal.WebApp.Controllers;

[Route("quote/{id:guid}/[action]")]
public class QuoteController(
	CardinalDbContext db,
	IConfiguration configuration,
	ITransactionalSession session,
	BusinessMetrics metrics
) : Controller {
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

	/// <summary>For the script on the "Valuing your car" page.</summary>
	[HttpGet]
	public IActionResult Valuation(Guid id) {
		var request = db.QuoteRequests.Find(id);
		if (request is null) return NotFound();
		return Json(new { Status = request.ValuationStatus.ToString() });
	}

	/// <summary>Looks up the car again, after a lookup that failed.</summary>
	[HttpPost]
	public async Task<IActionResult> Lookup(Guid id) {
		// Start a transaction. Until we commit it, nothing's saved, and nothing's sent.
		await session.Open(new SqlPersistenceOpenSessionOptions {
			// The default is two seconds, and customers are waiting.
			CommitDelayIncrement = TimeSpan.FromMilliseconds(500)
		});

		// Save our own changes in the same transaction.
		var sql = session.SynchronizedStorageSession.SqlPersistenceSession();
		db.Database.SetDbConnection(sql.Connection);
		db.Database.UseTransaction(sql.Transaction);

		var request = db.QuoteRequests.Find(id);
		if (request is null) return NotFound();
		if (request.VehicleLookupStatus != VehicleLookupStatus.Failed)
			return RedirectToAction(nameof(Vehicle), new { id });
		request.VehicleLookupStatus = VehicleLookupStatus.Pending;
		await session.Send(new LookupVehicle(id, request.Registration));
		var seconds = configuration.GetValue("Vehicles:DeadlineSeconds", 15);
		await session.Send(new StopWaitingForVehicle(id), Deadline.In(seconds));
		await db.SaveChangesAsync();

		await session.Commit();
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

		request.EmailAddress = form.EmailAddress;
		db.SaveChanges();
		return RedirectToAction(nameof(Value), new { id });
	}

	[HttpGet]
	public IActionResult Value(Guid id) {
		var request = db.QuoteRequests.Find(id);
		if (request is null) return NotFound();
		var lookingUp = request.ValuationStatus == ValuationStatus.Pending;
		if (lookingUp) return View("ValueLookingUp", request);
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
			RoundId = Guid.NewGuid(),
			CoverType = request.CoverType ?? CoverType.Comprehensive,
			NoClaimsYears = request.NoClaimsYears,
			StartDate = request.StartDate ?? DateOnly.FromDateTime(DateTime.Today).AddDays(1)
		});
	}

	[HttpPost]
	[RequiresTransactionalSession]
	public async Task<IActionResult> Cover(Guid id, CoverForm form) {
		// If the customer clicked twice, the second click waits here for the first to finish.
		var request = await db.LockRequestAsync(id, HttpContext.RequestAborted);
		if (request is null) return NotFound();

		var today = DateOnly.FromDateTime(DateTime.Today);
		if (form.StartDate < today || form.StartDate > today.AddDays(60)) {
			ModelState.AddModelError(
				nameof(form.StartDate),
				"Your cover must start in the next 60 days."
			);
		}
		if (!ModelState.IsValid) return View(form);

		// If we've already had this form, with the same answers, the customer clicked twice. If the
		// answers are different, they used the Back button to change them, and they want new quotes.
		var usedBefore = await db.QuoteRounds.AnyAsync(round => round.Id == form.RoundId);
		var sameAnswers = request.CoverType == form.CoverType
			&& request.NoClaimsYears == form.NoClaimsYears
			&& request.StartDate == form.StartDate;
		if (usedBefore && sameAnswers) return RedirectToAction(nameof(Quotes), new { id });

		request.CoverType = form.CoverType;
		request.NoClaimsYears = form.NoClaimsYears;
		request.StartDate = form.StartDate;
		var round = new QuoteRound {
			Id = usedBefore ? Guid.NewGuid() : form.RoundId!.Value,
			QuoteRequestId = id,
			StartedAt = DateTime.UtcNow,
			InsurersAsked = configuration.GetRequiredSection("Quotes:Insurers").Get<List<string>>()!
		};
		db.QuoteRounds.Add(round);
		var details = new QuoteRequested(
			round.Id,
			new(
				request.Registration,
				request.Make!,
				request.Model!,
				request.FuelType!.Value,
				request.YearOfManufacture!.Value,
				request.EngineSizeInCc,
				request.Value!.Value
			),
			new(
				request.Title!,
				request.FirstName!,
				request.LastName!,
				request.DateOfBirth!.Value,
				request.LicenceType!.Value,
				request.LicenceYears!.Value
			),
			new(form.CoverType!.Value, form.NoClaimsYears!.Value, form.StartDate!.Value)
		);
		await session.Send(new GetQuotes(details, round.InsurersAsked.Count));
		await db.SaveChangesAsync();
		metrics.QuotesRequested();
		return RedirectToAction(nameof(Quotes), new { id });
	}

	[HttpGet]
	public IActionResult Quotes(Guid id) {
		var round = FindLatestRound(id);
		if (round is null) return db.QuoteRequests.Any(request => request.Id == id)
			? RedirectToAction(nameof(Cover), new { id })
			: NotFound();
		return View(round);
	}

	/// <summary>The table of quotes on its own, for the script on the quotes page.</summary>
	[HttpGet]
	public IActionResult QuoteList(Guid id) {
		var round = FindLatestRound(id);
		if (round is null) return NotFound();
		return PartialView("_QuoteList", round);
	}

	private QuoteRound? FindLatestRound(Guid id)
		=> db.QuoteRounds
			.Include(round => round.QuoteRequest)
			.Include(round => round.Quotes)
			.Where(round => round.QuoteRequestId == id)
			.OrderByDescending(round => round.StartedAt)
			.FirstOrDefault();
}