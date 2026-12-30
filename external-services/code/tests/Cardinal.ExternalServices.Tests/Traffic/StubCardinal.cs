using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cardinal.ExternalServices.Tests.Traffic;

/// <summary>
/// Just enough of Cardinal's website for one customer to buy a policy. It uses a real port, as the
/// simulator needs real cookies, redirects and web sockets.
/// </summary>
public sealed class StubCardinal : IAsyncDisposable {
	public static readonly Guid Id = Guid.NewGuid();

	private WebApplication app = null!;

	private int checks;

	private int lookups;

	public Uri Url => new(app.Urls.Single());

	public bool CarIsNeverFound { get; init; }

	public bool LookupNeverFinishes { get; init; }

	public bool RejectsDrivers { get; init; }

	public bool CoverIsBroken { get; init; }

	public bool QuotesNeverArrive { get; init; }

	public bool QuotesArrived { get; set; }

	public Guid? Watching { get; set; }

	public string? Bought { get; private set; }

	public int Lookups => lookups;

	public Task TellBrowserAsync()
		=> app.Services.GetRequiredService<IHubContext<StubHub>>()
			.Clients.All.SendAsync("QuotesChanged");

	public async Task<StubCardinal> StartAsync() {
		var builder = WebApplication.CreateSlimBuilder();
		builder.WebHost.UseUrls("http://127.0.0.1:0");
		builder.Logging.ClearProviders();
		builder.Services.AddSignalR();
		builder.Services.AddSingleton(this);
		app = builder.Build();
		app.UseWebSockets();
		app.MapHub<StubHub>("/hubs/quotes");

		var quote = $"/quote/{Id}";
		app.MapGet("/", (HttpContext context) => {
			context.Response.Cookies.Append("antiforgery", "cookie");
			return Form("""
				<input name="Registration" /><input type="hidden" name="token" value="secret" />
				""");
		});
		app.MapPost("/", async (HttpContext context) => {
			var form = await context.Request.ReadFormAsync();
			var genuine = form["token"] == "secret" && context.Request.Cookies["antiforgery"] == "cookie";
			if (!genuine) return Results.BadRequest();
			lookups++;
			return Results.Redirect($"{quote}/vehicle");
		});
		app.MapGet($"{quote}/vehicle", () => {
			if (LookupNeverFinishes || checks < 2)
				return Html($"""<p data-status-url="{quote}/status"></p>""");
			return CarIsNeverFound
				? Html($"""<form method="post" action="{quote}/lookup"><button>Try Again</button></form>""")
				: Form("""<input name="EmailAddress" />""");
		});
		app.MapGet($"{quote}/status", () => {
			var pending = LookupNeverFinishes || ++checks < 2;
			return Results.Json(new { Status = pending ? "Pending" : "Found" });
		});
		app.MapPost($"{quote}/lookup", () => {
			lookups++;
			checks = 0;
			return Results.Redirect($"{quote}/vehicle");
		});
		app.MapPost($"{quote}/vehicle", () => Results.Redirect($"{quote}/value"));
		app.MapGet($"{quote}/value", () => Form("""<input name="Value" value="5000" />"""));
		app.MapPost($"{quote}/value", () => Results.Redirect($"{quote}/driver"));
		app.MapGet($"{quote}/driver", () => Form("""<input name="DateOfBirth" />"""));
		app.MapPost($"{quote}/driver", () => RejectsDrivers
			? Form("""
				<input name="DateOfBirth" />
				<span class="field-validation-error">Check your date of birth.</span>
				""")
			: Results.Redirect($"{quote}/cover"));
		app.MapGet($"{quote}/cover", () => Form("""
			<select name="CoverType"><option value="1">Comprehensive</option></select>
			"""));
		app.MapPost($"{quote}/cover", () => CoverIsBroken
			? Results.InternalServerError()
			: Results.Redirect($"{quote}/quotes"));
		app.MapGet($"{quote}/quotes", () => Html($"""
			<div data-quote-request-id="{Id}" data-list-url="{quote}/quotelist">{QuoteList()}</div>
			"""));
		app.MapGet($"{quote}/quotelist", () => Html(QuoteList()));
		app.MapPost("/quote/{insurer}/buy", (string insurer) => {
			Bought = insurer;
			return Results.Redirect("/pay/ps_123");
		});
		app.MapGet("/pay/ps_123", () => Html("""
			<form method="post"><button name="action" value="confirm">Confirm payment</button></form>
			"""));
		app.MapPost("/pay/ps_123", async (HttpContext context) => {
			var form = await context.Request.ReadFormAsync();
			checks = 0;
			return form["action"] == "confirm"
				? Results.Redirect("/purchase/1/progress")
				: Html("<h1>You haven't paid</h1>");
		});
		app.MapGet("/purchase/1/progress", () => checks < 2
			? Html("""<p data-state="Activating" data-state-url="/purchase/1/state"></p>""")
			: Html("<h1>You're insured!</h1>"));
		app.MapGet("/purchase/1/state", () => Results.Json(new {
			State = ++checks < 2 ? "Activating" : "Completed"
		}));
		await app.StartAsync(TestContext.Current.CancellationToken);
		return this;
	}

	private string QuoteList() {
		var bullfrog = QuotesArrived && !QuotesNeverArrive
			? """
				<td><strong>£1,234.50</strong></td>
				<td><form method="post" action="/quote/bullfrog/buy"></form></td>
				"""
			: """<td><span class="spinner"></span> Waiting for an answer</td>""";
		return $"""
			<table class="quotes"><tbody>
			<tr><th>Aardvark</th><td><strong>£2,000.00</strong></td>
				<td><form method="post" action="/quote/aardvark/buy"></form></td></tr>
			<tr><th>Bullfrog</th>{bullfrog}</tr>
			<tr><th>Capybara</th><td>No quote. Too fast.</td></tr>
			<tr><th>Dormouse</th><td>Sorry, they didn't answer in time.</td></tr>
			</tbody></table>
			""";
	}

	private static IResult Form(string fields) => Html($"""<form method="post">{fields}</form>""");

	private static IResult Html(string body) => Results.Content(body, "text/html; charset=utf-8");

	public ValueTask DisposeAsync() => app.DisposeAsync();
}