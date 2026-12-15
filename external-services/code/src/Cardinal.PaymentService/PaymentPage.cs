using System.Globalization;
using System.Net;

namespace Cardinal.PaymentService;

/// <summary>
/// The page a customer pays on. It's deliberately, obviously fake: there's nowhere to type card details,
/// so nobody can mistake it for a real payment page.
/// </summary>
public static class PaymentPage {
	public static IResult Render(Session session) {
		var amount = Money(session.Amount, session.Currency);
		var description = WebUtility.HtmlEncode(session.Description);
		var body = session.Status switch {
			SessionStatus.Open => $"""
				<p class="amount">You are paying <strong>{amount}</strong></p>
				<p>for <strong>{description}</strong></p>
				<form method="post">
					<button name="action" value="confirm" class="confirm">Confirm payment</button>
					<button name="action" value="cancel" class="cancel">Cancel</button>
				</form>
				""",
			_ => $"""
				<p class="amount">{amount} for <strong>{description}</strong></p>
				<p>This payment session is <strong>{session.Status.ToString().ToLowerInvariant()}</strong>. There's nothing more to do here.</p>
				"""
		};

		return Results.Content($$"""
			<!DOCTYPE html>
			<html lang="en-GB">
			<head>
				<meta charset="utf-8">
				<meta name="viewport" content="width=device-width, initial-scale=1">
				<title>SIMULATED payment</title>
				<style>
					body { font: 18px/1.5 system-ui, sans-serif; max-width: 36rem; margin: 2rem auto; padding: 0 1rem; text-align: center; }
					.banner { background: repeating-linear-gradient(45deg, #ffd400, #ffd400 20px, #111 20px, #111 40px); padding: .5rem; border-radius: 6px; }
					.banner p { background: #ffd400; color: #111; margin: 0; padding: 1rem; font-weight: bold; border-radius: 4px; }
					.amount { font-size: 2rem; margin: 2rem 0 .5rem; }
					button { font: inherit; font-size: 1.2rem; padding: .75rem 2rem; margin: 1rem .5rem; border-radius: 6px; border: 0; cursor: pointer; }
					.confirm { background: #1a7f37; color: white; }
					.cancel { background: #ddd; color: #111; }
				</style>
			</head>
			<body>
				<div class="banner"><p>THIS IS A SIMULATION. No money will move, and you'll never be asked for card details.</p></div>
				{{body}}
				<p><small>Cardinal Payments simulator &middot; session {{session.Id}}</small></p>
			</body>
			</html>
			""", "text/html; charset=utf-8");
	}

	public static string Money(long minor, string currency) {
		var amount = (minor / 100m).ToString("N2", CultureInfo.InvariantCulture);
		return currency == "GBP" ? $"£{amount}" : $"{amount} {currency}";
	}
}
