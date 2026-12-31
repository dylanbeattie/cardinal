using System.Diagnostics.Metrics;
using Cardinal.Messages;
using Cardinal.WebApp.Data;
using Cardinal.WebApp.Purchases;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;

namespace Cardinal.Tests;

public sealed class BusinessMetricsTests : IDisposable {
	private readonly CardinalApp app = new();

	[Fact]
	public async Task We_know_how_long_each_insurer_took() {
		using var times = Collect("cardinal.insurer.response_time");
		var round = app.SaveRound(round => round.StartedAt = DateTime.UtcNow.AddSeconds(-4));

		await app.Receive(new QuoteReceived(round.Id, "Aardvark", "AQ-1", 207.52m, 250));

		var time = times.GetMeasurementSnapshot().ShouldHaveSingleItem();
		time.Value.ShouldBeInRange(4, 10);
		time.Tags["insurer"].ShouldBe("Aardvark");
		time.Tags["answer"].ShouldBe("Quoted");
	}

	[Fact]
	public async Task A_payment_and_its_refund_are_both_counted() {
		using var received = Collect("cardinal.payments.received");
		using var refunded = Collect("cardinal.payments.refunded");
		using var sold = Collect<long>("cardinal.policies.sold");
		var id = app.SavePurchase(PurchaseState.AwaitingPayment);

		await app.Receive(new UpdatePurchase(id, PurchaseState.Activating, "pay_1", null));
		await app.Receive(new UpdatePurchase(id, PurchaseState.Refunding, "pay_1", null));
		await app.Receive(new UpdatePurchase(id, PurchaseState.Refunded, "pay_1", null));

		received.GetMeasurementSnapshot().ShouldHaveSingleItem().Value.ShouldBe(207.52);
		refunded.GetMeasurementSnapshot().ShouldHaveSingleItem().Value.ShouldBe(207.52);
		sold.GetMeasurementSnapshot().ShouldBeEmpty();
	}

	[Fact]
	public async Task Hearing_about_a_payment_twice_only_counts_it_once() {
		using var received = Collect("cardinal.payments.received");
		var id = app.SavePurchase(PurchaseState.AwaitingPayment);

		await app.Receive(new UpdatePurchase(id, PurchaseState.Activating, "pay_1", null));
		await app.Receive(new UpdatePurchase(id, PurchaseState.Activating, "pay_1", null));

		received.GetMeasurementSnapshot().ShouldHaveSingleItem();
	}

	private MetricCollector<double> Collect(string name) => Collect<double>(name);

	private MetricCollector<T> Collect<T>(string name) where T : struct
		=> new(app.Services.GetRequiredService<IMeterFactory>(), "Cardinal.WebApp", name);

	public void Dispose() => app.Dispose();
}