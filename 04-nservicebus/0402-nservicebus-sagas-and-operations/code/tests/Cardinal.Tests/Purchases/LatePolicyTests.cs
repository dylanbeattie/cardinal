using Cardinal.Messages;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Purchases;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using NServiceBus.Testing;

namespace Cardinal.Tests.Purchases;

public sealed class LatePolicyTests : IDisposable {
	private readonly CardinalApp app = new();
	private readonly FakeLogger<LatePolicyHandler> logger = new();

	[Fact]
	public async Task If_we_refunded_a_customer_who_has_a_policy_somebody_needs_to_know() {
		var id = app.SavePurchase(PurchaseState.Refunded);

		await Receive(new PolicyActivated(id, "AP-1"));

		logger.LatestRecord.Level.ShouldBe(LogLevel.Error);
		logger.LatestRecord.Message.ShouldContain("AP-1");
	}

	[Fact]
	public async Task Hearing_about_a_finished_policy_twice_is_fine() {
		var id = app.SavePurchase(PurchaseState.Completed);

		await Receive(new PolicyActivated(id, "AP-1"));

		logger.Collector.Count.ShouldBe(0);
	}

	private async Task Receive(PolicyActivated message) {
		await using var scope = app.Services.CreateAsyncScope();
		var db = scope.ServiceProvider.GetRequiredService<CardinalDbContext>();
		await new LatePolicyHandler(db, logger)
			.Handle(message, new TestableMessageHandlerContext());
	}

	public void Dispose() => app.Dispose();
}