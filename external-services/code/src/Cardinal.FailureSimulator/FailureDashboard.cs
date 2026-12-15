using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;

namespace Cardinal.FailureSimulator;

public static class FailureDashboard {
	/// <summary>
	/// Maps the dashboard: an HTML page at the pattern (default /failures) for changing the
	/// settings, and a JSON API at {pattern}/settings (GET and PUT). There's no authentication:
	/// these are local demo services.
	/// </summary>
	public static RouteGroupBuilder MapFailureSimulationDashboard(this IEndpointRouteBuilder endpoints, string pattern = "/failures") {
		var group = endpoints.MapGroup(pattern).ExcludeFromDescription();

		group.MapGet("", (HttpContext context, FailureSettingsStore store, IHostEnvironment environment)
			=> Page(environment, store.Current, saved: context.Request.Query.ContainsKey("saved")));

		group.MapPost("", async (HttpContext context, FailureSettingsStore store, IHostEnvironment environment) => {
			var form = await context.Request.ReadFormAsync(context.RequestAborted);
			var (settings, errors) = FailureDashboardPage.ParseForm(form, store.Current);
			if (errors.Count == 0) errors = store.TryUpdate(settings);
			if (errors.Count > 0) return Page(environment, settings, errors: errors, statusCode: StatusCodes.Status400BadRequest);
			return Results.Redirect($"{context.Request.PathBase}{context.Request.Path}?saved=1");
		});

		group.MapGet("/settings", (FailureSettingsStore store)
			=> Results.Json(store.Current, FailureJsonContext.Default.FailureSettings));

		group.MapPut("/settings", async (HttpContext context, FailureSettingsStore store) => {
			FailureSettings? settings;
			try {
				settings = await context.Request.ReadFromJsonAsync(FailureJsonContext.Default.FailureSettings, context.RequestAborted);
			} catch (JsonException) {
				settings = null;
			}
			if (settings is null) return Problems.Problem(StatusCodes.Status400BadRequest, "The request body isn't valid settings JSON.");
			var errors = store.TryUpdate(settings);
			if (errors.Count > 0) return Problems.ValidationProblem(errors);
			return Results.Json(store.Current, FailureJsonContext.Default.FailureSettings);
		});

		return group;
	}

	private static IResult Page(
		IHostEnvironment environment,
		FailureSettings settings,
		bool saved = false,
		Dictionary<string, string[]>? errors = null,
		int statusCode = StatusCodes.Status200OK
	) => Results.Content(
		FailureDashboardPage.Render(environment.ApplicationName, settings, errors ?? [], saved),
		"text/html; charset=utf-8",
		statusCode: statusCode
	);
}
