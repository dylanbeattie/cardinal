using System.Collections.Concurrent;
using System.Diagnostics;
using Cardinal.Messages;
using Cardinal.WebApp.Messaging;
using Microsoft.EntityFrameworkCore;

namespace Cardinal.Tests.Messaging;

public sealed class TracingTests : IDisposable {
	private readonly CardinalApp app = new();

	[Fact]
	public void A_message_in_the_outbox_remembers_its_trace() {
		using var request = new Activity("GET /").Start();

		app.Query(db => {
			new OutboxMessageBus(db).SendAsync(new SendEmail("alex@example.com", "Hello", "Hello"));
			return db.SaveChanges();
		});

		var traceParent = app.Query(db => db.OutboxMessages.Single()).TraceParent;
		ActivityContext.Parse(traceParent!, null).TraceId.ShouldBe(request.TraceId);
	}

	[Fact]
	public void We_only_record_a_query_if_its_part_of_something() {
		var database = app.Query(db => db.Database.GetDbConnection().Database);
		var queries = new ConcurrentBag<Activity>();
		using var listener = new ActivityListener();
		listener.ShouldListenTo = source => source.Name == "Npgsql";
		listener.Sample = (ref _) => ActivitySamplingResult.AllData;
		// Other tests are running at the same time, with databases of their own.
		// Opening a connection is recorded as well, but it doesn't have a query.
		listener.ActivityStopped = activity => {
			if (activity.GetTagItem("db.namespace") as string != database) return;
			if (activity.GetTagItem("db.query.text") is not null) queries.Add(activity);
		};
		ActivitySource.AddActivityListener(listener);

		app.Query(db => db.Quotes.Count());
		queries.ShouldBeEmpty();

		using var request = new Activity("GET /").Start();
		app.Query(db => db.Quotes.Count());
		queries.ShouldHaveSingleItem().TraceId.ShouldBe(request.TraceId);
	}

	public void Dispose() => app.Dispose();
}