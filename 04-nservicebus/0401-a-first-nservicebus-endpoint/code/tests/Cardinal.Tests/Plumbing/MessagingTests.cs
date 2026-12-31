using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using Cardinal.Plumbing;
using Cardinal.Tests.Containers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace Cardinal.Tests.Plumbing;

/// <summary>Sends real messages through a real RabbitMQ.</summary>
public sealed class MessagingTests(RabbitMqFixture rabbitmq) : IAsyncDisposable {
	private readonly List<IHost> hosts = [];

	private static CancellationToken Cancel => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Copies_of_a_service_share_the_commands() {
		var first = await StartService<CommandA>("vehicle-service");
		var second = await StartService<CommandA>("vehicle-service");

		for (var i = 0; i < 20; i++) await Bus.SendAsync(new CommandA(i), Cancel);

		await WaitUntil(() => first.Received.Count + second.Received.Count == 20);
		first.Received.ShouldNotBeEmpty();
		second.Received.ShouldNotBeEmpty();
	}

	[Fact]
	public async Task Every_subscriber_gets_its_own_copy_of_an_event() {
		var web = await StartService<EventB>("webapp");
		var valuation = await StartService<EventB>("valuation-service");

		await Bus.PublishAsync(new EventB(1), Cancel);

		await WaitUntil(() => web.Received.Count == 1 && valuation.Received.Count == 1);
	}

	[Fact]
	public async Task A_command_waits_until_theres_somebody_to_receive_it() {
		await StartService<EventB>("sender-only");
		await Bus.SendAsync(new CommandC(1), Cancel);

		var receiver = await StartService<CommandC>("late-service");

		await WaitUntil(() => receiver.Received.Count == 1);
	}

	[Fact]
	public async Task If_a_handler_fails_the_message_comes_back() {
		var service = await StartService<CommandD>("failing-service", failures: 1);

		await Bus.SendAsync(new CommandD(1), Cancel);

		await WaitUntil(() => service.Received.Count == 1);
		service.Attempts.ShouldBe(2);
	}

	[Fact]
	public async Task If_a_handler_always_fails_the_message_ends_up_with_the_dead_letters() {
		var service = await StartService<CommandE>("hopeless-service", failures: 100);

		await Bus.SendAsync(new CommandE(1), Cancel);

		await WaitForDeadLetter("CommandE");
		service.Attempts.ShouldBe(4);
	}

	[Fact]
	public async Task Garbage_goes_straight_to_the_dead_letters() {
		var service = await StartService<CommandF>("service");

		await hosts[0].Services
			.GetRequiredService<RabbitMqMessageBus>()
			.SendAsync(new(Guid.NewGuid(), "CommandF", IsEvent: false, "{ \"numb"), Cancel);

		await WaitForDeadLetter("CommandF");
		service.Attempts.ShouldBe(0);
	}

	[Fact]
	public async Task Handling_a_message_is_part_of_the_senders_trace() {
		using var listener = ListenToPlumbing();
		var service = await StartService<CommandG>("traced-service", failures: 1);
		using var request = new Activity("GET /").Start();

		await Bus.SendAsync(new CommandG(1), Cancel);

		await WaitUntil(() => service.Received.Count == 1);
		service.Traces.ShouldBe([request.TraceId, request.TraceId]);
	}

	[Fact]
	public async Task Every_attempt_at_a_message_is_measured() {
		var service = await StartService<CommandH>("measured-service", failures: 1);
		using var times = new MetricCollector<double>(
			hosts[0].Services.GetRequiredService<IMeterFactory>(),
			"Cardinal.Plumbing",
			"cardinal.message.handling_time"
		);

		await Bus.SendAsync(new CommandH(1), Cancel);

		await WaitUntil(() => times.GetMeasurementSnapshot().Count == 2);
		service.Received.Count.ShouldBe(1);
		times.GetMeasurementSnapshot()
			.Select(time => time.Tags["error_type"])
			.ShouldBe(["InvalidOperationException", "none"]);
	}

	/// <summary>Nothing starts a span unless somebody's listening.</summary>
	private static ActivityListener ListenToPlumbing() {
		var listener = new ActivityListener {
			ShouldListenTo = source => source.Name == "Cardinal.Plumbing",
			Sample = (ref ActivityCreationOptions<ActivityContext> _)
				=> ActivitySamplingResult.AllDataAndRecorded
		};
		ActivitySource.AddActivityListener(listener);
		return listener;
	}

	/// <summary>Tests share the dead letters, so put back any that aren't ours.</summary>
	private async Task WaitForDeadLetter(string type) {
		await using var channel = await hosts[0].Services
			.GetRequiredService<RabbitMqConnection>()
			.CreateChannelAsync(new(false, false), Cancel);
		await WaitUntil(async () => {
			var letter = await channel.BasicGetAsync("DeadLetters", autoAck: false, Cancel);
			if (letter is null) return false;
			if (letter.BasicProperties.Type == type) {
				await channel.BasicAckAsync(letter.DeliveryTag, multiple: false, Cancel);
				return true;
			}
			await channel.BasicNackAsync(letter.DeliveryTag, multiple: false, requeue: true, Cancel);
			return false;
		});
	}

	private IMessageBus Bus => hosts[0].Services.GetRequiredService<IMessageBus>();

	private async Task<Recorder> StartService<T>(string name, int failures = 0) {
		var recorder = new Recorder { Failures = failures };
		var builder = Host.CreateEmptyApplicationBuilder(new() { ApplicationName = name });
		builder.Configuration["ConnectionStrings:rabbitmq"] = rabbitmq.ConnectionString;
		builder.Logging.ClearProviders();
		builder.Services.AddSingleton(recorder);
		builder.Services.AddMessaging();
		builder.Services.AddMessageHandler<T, RecordingHandler<T>>();
		var host = builder.Build();
		await host.StartAsync(Cancel);
		hosts.Add(host);
		await WaitUntilReady(
			host,
			typeof(T).IsAssignableTo(typeof(IEvent)) ? $"{name}.{typeof(T).Name}" : typeof(T).Name
		);
		return recorder;
	}

	/// <summary>
	/// If we publish an event before a subscriber has created its queue, that subscriber never gets
	/// it.
	/// </summary>
	private static async Task WaitUntilReady(IHost host, string queue) {
		var connection = host.Services.GetRequiredService<RabbitMqConnection>();
		for (var i = 0; i < 100; i++) {
			try {
				await using var channel = await connection.CreateChannelAsync(new(false, false), Cancel);
				if (await channel.ConsumerCountAsync(queue, Cancel) > 0) return;
			} catch (OperationInterruptedException) {
				// The queue doesn't exist yet.
			}
			await Task.Delay(50, Cancel);
		}
		throw new TimeoutException($"Nobody's receiving messages from {queue}.");
	}

	private static Task WaitUntil(Func<bool> condition)
		=> WaitUntil(() => Task.FromResult(condition()));

	private static async Task WaitUntil(Func<Task<bool>> condition) {
		for (var i = 0; i < 1000; i++) {
			if (await condition()) return;
			await Task.Delay(10, Cancel);
		}
		throw new TimeoutException();
	}

	public async ValueTask DisposeAsync() {
		foreach (var host in hosts) {
			await host.StopAsync(CancellationToken.None);
			await ((IAsyncDisposable) host).DisposeAsync();
		}
	}

	private sealed record CommandA(int Number) : ICommand;
	private sealed record EventB(int Number) : IEvent;
	private sealed record CommandC(int Number) : ICommand;
	private sealed record CommandD(int Number) : ICommand;
	private sealed record CommandE(int Number) : ICommand;
	private sealed record CommandF(int Number) : ICommand;
	private sealed record CommandG(int Number) : ICommand;
	private sealed record CommandH(int Number) : ICommand;

	private sealed class Recorder {
		public ConcurrentBag<object> Received { get; } = [];
		public ConcurrentQueue<ActivityTraceId> Traces { get; } = [];
		public int Attempts;
		public int Failures;
	}

	private sealed class RecordingHandler<T>(Recorder recorder) : IMessageHandler<T> {
		public Task HandleAsync(T message, CancellationToken cancel) {
			if (Activity.Current is { } activity) recorder.Traces.Enqueue(activity.TraceId);
			var attempt = Interlocked.Increment(ref recorder.Attempts);
			if (attempt <= recorder.Failures) throw new InvalidOperationException("Failing on purpose.");
			recorder.Received.Add(message!);
			return Task.CompletedTask;
		}
	}
}