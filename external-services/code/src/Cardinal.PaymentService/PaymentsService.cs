using Cardinal.FailureSimulator;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Cardinal.PaymentService;

/// <summary>
/// A payment provider, with the same flow as Stripe's hosted checkout: create a session, send the
/// customer to pay, get them back, then check the session (or wait for the callback).
/// </summary>
public static class PaymentsService {
	public static WebApplicationBuilder AddPayments(this WebApplicationBuilder builder) {
		var services = builder.Services;
		services.AddOpenApi();
		services.AddProblemDetails();
		services.AddFailureSimulation(builder.Configuration);
		services.TryAddSingleton(TimeProvider.System);
		services.Configure<PaymentOptions>(builder.Configuration.GetSection(PaymentOptions.SECTION_NAME));
		services.AddSingleton<ApiKeyFilter>();
		services.AddSingleton<SessionStore>();
		services.ConfigureHttpJsonOptions(options => options.SerializerOptions.TypeInfoResolverChain.Insert(0, PaymentJsonContext.Default));
		services.AddHttpClient<CallbackSender>(client => client.Timeout = TimeSpan.FromSeconds(10));
		return builder;
	}

	public static WebApplication MapPayments(this WebApplication app) {
		app.UseFailureSimulation();
		app.MapOpenApi();

		var api = app.MapGroup("/v1/sessions")
			.AddEndpointFilter<ApiKeyFilter>()
			.WithFailureSimulation();
		api.MapPost("", CreateSession);
		api.MapGet("/{id}", GetSession);
		api.MapPost("/{id}/refund", Refund);

		// The customer's page never fails on purpose: the simulation is of the API, not the customer.
		app.MapGet("/pay/{id}", ShowPaymentPage).ExcludeFromDescription();
		app.MapPost("/pay/{id}", Pay).DisableAntiforgery().ExcludeFromDescription();

		app.MapFailureSimulationDashboard();
		return app;
	}

	private static IResult CreateSession(CreateSessionRequest request, HttpContext context, SessionStore store, TimeProvider time, IOptions<PaymentOptions> options) {
		var errors = new Dictionary<string, string[]>();
		if (request.Amount is null) errors["amount"] = ["Required, in pence."];
		else if (request.Amount is < 1 or > 10_000_000) errors["amount"] = ["Must be from 1 to 10000000 (pence)."];
		var currency = request.Currency?.Trim().ToUpperInvariant() ?? "GBP";
		if (currency != "GBP") errors["currency"] = ["Only GBP is supported."];
		if (String.IsNullOrWhiteSpace(request.Description)) errors["description"] = ["Required: the customer sees it."];
		var success = AbsoluteUrl(request.SuccessUrl, "successUrl", errors, required: true);
		var cancel = AbsoluteUrl(request.CancelUrl, "cancelUrl", errors, required: true);
		var callback = AbsoluteUrl(request.CallbackUrl, "callbackUrl", errors, required: false);
		if (errors.Count > 0) return Results.ValidationProblem(errors);

		var now = time.GetUtcNow();
		var session = store.Add(new Session {
			Id = SessionStore.NewId("ps_"),
			Amount = request.Amount!.Value,
			Currency = currency,
			Description = request.Description!.Trim(),
			Reference = request.Reference?.Trim(),
			SuccessUrl = success!,
			CancelUrl = cancel!,
			CallbackUrl = callback,
			CreatedAt = now,
			ExpiresAt = now.AddMinutes(options.Value.SessionLifetimeMinutes)
		});
		return Results.Created($"/v1/sessions/{session.Id}", ToResponse(session, context.Request));
	}

	private static IResult GetSession(string id, HttpContext context, SessionStore store) {
		var session = store.Find(id);
		return session is null ? SessionNotFound(id) : Results.Ok(ToResponse(session, context.Request));
	}

	private static IResult Refund(string id, HttpContext context, SessionStore store) {
		var (change, session) = store.Refund(id);
		return change switch {
			SessionChange.Done => Results.Ok(ToResponse(session!, context.Request)),
			SessionChange.WrongStatus => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Can't refund",
				detail: $"Session {id} is {Status(session!.Status)}: only a paid session can be refunded."),
			_ => SessionNotFound(id)
		};
	}

	private static IResult ShowPaymentPage(string id, SessionStore store) {
		var session = store.Find(id);
		return session is null
			? Results.Content("<!DOCTYPE html><title>Not found</title><p>There's no payment session with that ID.</p>", "text/html", statusCode: StatusCodes.Status404NotFound)
			: PaymentPage.Render(session);
	}

	private static async Task<IResult> Pay(string id, HttpContext context, SessionStore store, CallbackSender callbacks) {
		var form = await context.Request.ReadFormAsync(context.RequestAborted);
		var confirm = form["action"] == "confirm";
		var (change, session) = confirm ? store.Pay(id) : store.Cancel(id);
		if (change == SessionChange.NotFound) return ShowPaymentPage(id, store);
		if (change == SessionChange.WrongStatus) return PaymentPage.Render(session!);

		if (confirm && session!.CallbackUrl is { } callbackUrl) {
			// Like a real provider, the callback doesn't hold up the customer's redirect.
			var paymentEvent = new PaymentEvent("session.paid", ToResponse(session, context.Request));
			_ = Task.Run(() => callbacks.SendAsync(callbackUrl, paymentEvent));
		}

		var returnUrl = confirm ? session!.SuccessUrl : session!.CancelUrl;
		return Results.Redirect(QueryHelpers.AddQueryString(returnUrl.ToString(), "session_id", session.Id));
	}

	private static Uri? AbsoluteUrl(string? value, string field, Dictionary<string, string[]> errors, bool required) {
		if (String.IsNullOrWhiteSpace(value)) {
			if (required) errors[field] = ["Required."];
			return null;
		}
		if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https") return uri;
		errors[field] = ["Must be an absolute http or https URL."];
		return null;
	}

	private static IResult SessionNotFound(string id)
		=> Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Session not found", detail: $"There's no session {id}.");

	private static string Status(SessionStatus status) => status.ToString().ToLowerInvariant();

	private static SessionResponse ToResponse(Session session, HttpRequest request) => new() {
		Id = session.Id,
		Status = Status(session.Status),
		Amount = session.Amount,
		Currency = session.Currency,
		Description = session.Description,
		Reference = session.Reference,
		PaymentUrl = $"{request.Scheme}://{request.Host}{request.PathBase}/pay/{session.Id}",
		PaymentReference = session.PaymentReference,
		CreatedAt = session.CreatedAt,
		ExpiresAt = session.ExpiresAt,
		PaidAt = session.PaidAt,
		RefundedAt = session.RefundedAt
	};
}
