using Cardinal.Messages;
using Cardinal.Plumbing;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Cardinal.Tests.Messaging;

public sealed class InboxTests : IDisposable {
	private readonly CardinalApp app = new();
	private readonly Guid messageId = Guid.NewGuid();
	private int handled;

	[Fact]
	public async Task A_message_is_only_handled_once() {
		await Handle(_ => { });
		await Handle(_ => { });

		handled.ShouldBe(1);
	}

	[Fact]
	public async Task If_the_handler_fails_nothing_is_saved_and_we_can_try_again() {
		app.SaveRequest();
		await Should.ThrowAsync<InvalidOperationException>(() => Handle(db => {
			db.QuoteRequests.Single().Make = "FORD";
			db.SaveChanges();
			throw new InvalidOperationException("Failing on purpose.");
		}));
		app.Query(db => db.QuoteRequests.Single()).Make.ShouldBe("SEAT");

		await Handle(_ => { });

		handled.ShouldBe(2);
	}

	[Fact]
	public async Task Messages_are_saved_with_everything_else_or_not_at_all() {
		await Should.ThrowAsync<InvalidOperationException>(() => Handle(db => {
			new OutboxMessageBus(db).SendAsync(new SendEmail("alex@example.com", "Hello", "Hello"));
			db.SaveChanges();
			throw new InvalidOperationException("Failing on purpose.");
		}));
		app.Query(db => db.OutboxMessages.Count()).ShouldBe(0);

		await Handle(
			db => new OutboxMessageBus(db).SendAsync(new SendEmail("alex@example.com", "Hello", "Hello"))
		);

		var message = app.Query(db => db.OutboxMessages.Single());
		message.Type.ShouldBe("SendEmail");
		message.IsEvent.ShouldBeFalse();
		message.Body.ShouldContain("alex@example.com");
	}

	[Fact]
	public async Task If_two_copies_arrive_at_once_only_one_is_saved() {
		_ = app.Services; // starts the app, so that they both use the same one
		// Neither carries on until both have started, so neither knows about the other.
		using var bothStarted = new Barrier(2);
		void AddMessage(CardinalDbContext db) {
			bothStarted.SignalAndWait(TimeSpan.FromSeconds(10)).ShouldBeTrue();
			new OutboxMessageBus(db).SendAsync(new SendEmail("alex@example.com", "Hello", "Hello"));
		}

		var copies = new[] { Task.Run(() => Handle(AddMessage)), Task.Run(() => Handle(AddMessage)) };
		await Should.ThrowAsync<DbUpdateException>(() => Task.WhenAll(copies));

		copies.Count(copy => copy.IsCompletedSuccessfully).ShouldBe(1);
		app.Query(db => db.OutboxMessages.Count()).ShouldBe(1);
	}

	private async Task Handle(Action<CardinalDbContext> action) {
		await using var scope = app.Services.CreateAsyncScope();
		var db = scope.ServiceProvider.GetRequiredService<CardinalDbContext>();
		await scope.ServiceProvider.GetRequiredService<IInbox>().HandleOnceAsync(messageId, () => {
			handled++;
			action(db);
			return Task.CompletedTask;
		}, TestContext.Current.CancellationToken);
	}

	public void Dispose() => app.Dispose();
}