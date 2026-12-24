using System.Diagnostics;
using Cardinal.Messages;
using Cardinal.WebApp.Messaging;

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

	public void Dispose() => app.Dispose();
}