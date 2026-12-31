using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using Cardinal.Messages;
using Cardinal.Plumbing;
using Cardinal.Tests.Containers;
using Cardinal.WebApp.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace Cardinal.Tests.Messaging;

/// <summary>Sends real messages through a real RabbitMQ.</summary>
public sealed class EndpointTests(RabbitMqFixture rabbitmq) : IAsyncDisposable {
	private readonly Recorder recorder = new();
	private readonly List<IHost> hosts = [];

	private static CancellationToken Cancel => TestContext.Current.CancellationToken;

	[Fact]
	public async Task An_email_in_our_outbox_gets_to_the_email_service() {
		using var listener = ListenToEverything();
		await StartEndpoint("Cardinal.EmailService");
		await using var app = new CardinalApp(rabbitmq);
		var email = new SendEmail("alex@example.com", "Hello", "Hello");
		using var request = new Activity("GET /").Start();

		var messageId = app.Query(db => {
			new OutboxMessageBus(db).SendAsync(email, Cancel);
			db.SaveChanges();
			return db.OutboxMessages.Local.Single().MessageId;
		});

		await WaitUntil(() => !recorder.Received.IsEmpty);
		recorder.Received.ShouldHaveSingleItem()
			.ShouldBe((email, messageId.ToString(), request.TraceId));
		await WaitUntil(() => app.Query(db => !db.OutboxMessages.Any()));
	}

	[Fact]
	public async Task A_request_is_saved_and_its_message_is_sent() {
		await StartEndpoint("Cardinal.VehicleService");
		await using var app = new CardinalApp(rabbitmq);

		(await SubmitRegistration(app)).ShouldBe(HttpStatusCode.Redirect);

		await WaitUntil(() => !recorder.Lookups.IsEmpty);
		var quoteRequest = app.Query(db => db.QuoteRequests.Single());
		recorder.Lookups.ShouldHaveSingleItem()
			.ShouldBe(new LookupVehicle(quoteRequest.Id, "AB12CDE"));
	}

	[Fact]
	public async Task If_we_cant_save_the_request_we_dont_send_the_message() {
		await StartEndpoint("Cardinal.VehicleService");
		await using var app = new CardinalApp(rabbitmq);
		app.Query(db => db.Database.ExecuteSql($"""DROP TABLE "QuoteRequests" CASCADE"""));

		(await SubmitRegistration(app)).ShouldBe(HttpStatusCode.InternalServerError);

		await Task.Delay(TimeSpan.FromSeconds(3), Cancel);
		recorder.Lookups.ShouldBeEmpty();
	}

	[Fact]
	public async Task A_message_that_always_fails_ends_up_in_the_error_queue() {
		var endpoint = await StartEndpoint("Cardinal.HopelessService");

		await endpoint.Services.GetRequiredService<IMessageSession>()
			.SendLocal(new Hopeless(), Cancel);

		await using var connection = await new ConnectionFactory {
			Uri = new(rabbitmq.ConnectionString)
		}.CreateConnectionAsync(Cancel);
		await using var channel = await connection.CreateChannelAsync(cancellationToken: Cancel);
		await WaitUntil(async () => await channel.MessageCountAsync("error", Cancel) == 1);
		recorder.Attempts.ShouldBe([false, false, true]);
	}

	private static async Task<HttpStatusCode> SubmitRegistration(CardinalApp app) {
		var browser = app.CreateBrowser();
		var page = await browser.GetStringAsync("/", Cancel);
		var token = page.Split("__RequestVerificationToken")[1].Split("value=\"")[1].Split('"')[0];
		var response = await browser.PostAsync("/", new FormUrlEncodedContent([
			new("Registration", "AB12CDE"),
			new("__RequestVerificationToken", token)
		]), Cancel);
		return response.StatusCode;
	}

	/// <summary>Nothing starts a span unless somebody's listening.</summary>
	private static ActivityListener ListenToEverything() {
		var listener = new ActivityListener {
			ShouldListenTo = source => source.Name.StartsWith("NServiceBus", StringComparison.Ordinal)
				|| source.Name == "Cardinal.Bridge",
			Sample = (ref ActivityCreationOptions<ActivityContext> _)
				=> ActivitySamplingResult.AllDataAndRecorded
		};
		ActivitySource.AddActivityListener(listener);
		return listener;
	}

	/// <summary>Starts a service that only has the handlers in this file.</summary>
	private async Task<IHost> StartEndpoint(string name) {
		var builder = Host.CreateEmptyApplicationBuilder(new());
		builder.Configuration["ConnectionStrings:rabbitmq"] = rabbitmq.ConnectionString;
		builder.Configuration["RabbitMq:ManagementUrl"] = rabbitmq.ManagementUrl;
		builder.Logging.ClearProviders();
		builder.Services.AddSingleton(recorder);
		builder.AddEndpoint(name, (endpoint, _) => endpoint.AssemblyScanner().ExcludeAssemblies(
			"Cardinal.Insurers.Aardvark",
			"Cardinal.Insurers.Bullfrog",
			"Cardinal.Insurers.Capybara",
			"Cardinal.Insurers.Common",
			"Cardinal.ValuationService",
			"Cardinal.VehicleService",
			"Cardinal.WebApp"
		));
		var host = builder.Build();
		await host.StartAsync(Cancel);
		hosts.Add(host);
		return host;
	}

	private static Task WaitUntil(Func<bool> condition)
		=> WaitUntil(() => Task.FromResult(condition()));

	private static async Task WaitUntil(Func<Task<bool>> condition) {
		for (var i = 0; i < 300; i++) {
			if (await condition()) return;
			await Task.Delay(50, Cancel);
		}
		throw new TimeoutException();
	}

	public async ValueTask DisposeAsync() {
		foreach (var host in hosts) {
			await host.StopAsync(CancellationToken.None);
			await ((IAsyncDisposable) host).DisposeAsync();
		}
	}

	public sealed record Hopeless : ICommand;

	public sealed class Recorder {
		public ConcurrentBag<(SendEmail, string, ActivityTraceId?)> Received { get; } = [];
		public ConcurrentBag<LookupVehicle> Lookups { get; } = [];

		/// <summary>Whether each attempt thought that it was the last one.</summary>
		public ConcurrentQueue<bool> Attempts { get; } = [];
	}

	public sealed class Handlers(Recorder recorder)
		: IHandleMessages<SendEmail>,
			IHandleMessages<LookupVehicle>,
			IHandleMessages<Hopeless> {

		public Task Handle(SendEmail message, IMessageHandlerContext context) {
			recorder.Received.Add((message, context.MessageId, Activity.Current?.TraceId));
			return Task.CompletedTask;
		}

		public Task Handle(LookupVehicle message, IMessageHandlerContext context) {
			recorder.Lookups.Add(message);
			return Task.CompletedTask;
		}

		public Task Handle(Hopeless message, IMessageHandlerContext context) {
			recorder.Attempts.Enqueue(context.IsLastTry);
			throw new InvalidOperationException("Failing on purpose.");
		}
	}
}
