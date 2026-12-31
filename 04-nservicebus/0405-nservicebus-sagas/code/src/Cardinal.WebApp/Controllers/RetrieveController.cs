using System.Text;
using Cardinal.Messages;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Messaging;
using Cardinal.WebApp.Models;
using Microsoft.AspNetCore.Mvc;
using NServiceBus.TransactionalSession;

namespace Cardinal.WebApp.Controllers;

/// <summary>For customers who've lost the link to their quotes.</summary>
[Route("retrieve")]
public class RetrieveController(
	CardinalDbContext db,
	IConfiguration configuration,
	ITransactionalSession bus
) : Controller {
	private const int MAXIMUM_LINKS = 10;

	[HttpGet]
	public IActionResult Index() => View(new RetrieveForm());

	[HttpPost]
	[RequiresTransactionalSession]
	public async Task<IActionResult> Index(RetrieveForm form) {
		if (!ModelState.IsValid) return View(form);

		var email = form.EmailAddress!.ToLowerInvariant();
		var rounds = db.QuoteRounds
			.Where(round => round.QuoteRequest!.EmailAddress!.ToLower() == email)
			.OrderByDescending(round => round.StartedAt)
			.Select(round => new {
				round.QuoteRequestId,
				round.StartedAt,
				round.QuoteRequest!.Make,
				round.QuoteRequest.Model,
				round.QuoteRequest.Registration
			})
			.AsEnumerable()
			.DistinctBy(round => round.QuoteRequestId)
			.Take(MAXIMUM_LINKS)
			.ToList();

		if (rounds.Count > 0) {
			var body = new StringBuilder();
			body.AppendLine("Here are your car insurance quotes:");
			body.AppendLine();
			foreach (var round in rounds) {
				var link = $"{configuration["PublicUrl"]}/quote/{round.QuoteRequestId}/quotes";
				body.AppendLine($"* {round.Make} {round.Model}, {round.Registration},"
					+ $" {round.StartedAt:d MMMM yyyy}: {link}");
			}
			await bus.Send(new SendEmail(
				form.EmailAddress,
				"Your car insurance quotes",
				body.ToString()
			));
			await db.SaveChangesAsync();
		}

		// Say the same thing whether or not we found any, so nobody can use this page to find out who
		// our customers are.
		return View("Sent", form);
	}
}