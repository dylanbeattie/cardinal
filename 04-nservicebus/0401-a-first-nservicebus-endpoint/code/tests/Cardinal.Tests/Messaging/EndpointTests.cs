using System.Collections.Concurrent;
using System.Diagnostics;
using Cardinal.Messages;
using Cardinal.Tests.Containers;
using Cardinal.WebApp.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cardinal.Tests.Messaging;

/// <summary>Sends real messages through a real RabbitMQ.</summary>
public sealed class EndpointTests(RabbitMqFixture rabbitmq) : IAsyncDisposable {
	private readonly Recorder recorder = new();
	private IHost? emailService;

	private static CancellationToken Cancel => TestContext.Current.CancellationToken;

	[Fact]
	public async Task An_email_in_our_outbox_gets_to_the_email_service() {
		using var listener = ListenToEverything();
		await StartEmailService();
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

	/// <summary>Starts an email service that only has the handler in this file.</summary>
	private async Task StartEmailService() {
		var builder = Host.CreateEmptyApplicationBuilder(new());
		builder.Logging.ClearProviders();
		builder.Services.AddSingleton(recorder);
		var endpoint = new EndpointConfiguration("Cardinal.EmailService");
		endpoint.UseTransport(new RabbitMQTransport(
			RoutingTopology.Conventional(QueueType.Quorum),
			rabbitmq.ConnectionString
		) {
			ManagementApiConfiguration = new(rabbitmq.ManagementUrl)
		});
		endpoint.UseSerialization<SystemJsonSerializer>();
		endpoint.EnableInstallers();
		builder.Services.AddNServiceBusEndpoint(endpoint);
		emailService = builder.Build();
		await emailService.StartAsync(Cancel);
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
		if (emailService is null) return;
		await emailService.StopAsync(CancellationToken.None);
		await ((IAsyncDisposable) emailService).DisposeAsync();
	}

	public sealed class Recorder {
		public ConcurrentBag<(SendEmail, string, ActivityTraceId?)> Received { get; } = [];
	}

	public sealed class Handler(Recorder recorder) : IHandleMessages<SendEmail> {
		public Task Handle(SendEmail message, IMessageHandlerContext context) {
			recorder.Received.Add((message, context.MessageId, Activity.Current?.TraceId));
			return Task.CompletedTask;
		}
	}
}
