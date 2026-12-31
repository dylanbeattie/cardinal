using Cardinal.Messages;
using Cardinal.WebApp.Quotes;
using Microsoft.Extensions.Configuration;
using NServiceBus.Testing;
using Result = NServiceBus.Testing.TestableSaga<
	Cardinal.WebApp.Quotes.QuotesSaga,
	Cardinal.WebApp.Quotes.QuotesSagaData
>.HandleResult;

namespace Cardinal.Tests.Quotes;

public sealed class QuotesSagaTests {
	private readonly Guid roundId = Guid.NewGuid();
	private readonly TestableSaga<QuotesSaga, QuotesSagaData> saga = new(
		() => new(new ConfigurationBuilder().Build())
	);

	[Fact]
	public async Task It_asks_the_insurers()
		=> (await Start()).FindPublishedMessage<QuoteRequested>()!.RoundId.ShouldBe(roundId);

	[Fact]
	public async Task When_every_insurer_has_answered_we_stop_waiting() {
		await Start();
		(await saga.Handle(Quote("Aardvark"))).Completed.ShouldBeFalse();
		var declined = new QuoteDeclined(roundId, "Capybara", "Too young.");
		(await saga.Handle(declined)).Completed.ShouldBeFalse();
		var last = await saga.Handle(Quote("Bullfrog"));

		last.Completed.ShouldBeTrue();
		last.FindSentMessage<CompleteRound>().ShouldBe(new(roundId));
		(await Wait(60)).ShouldBeEmpty();
	}

	[Fact]
	public async Task At_the_deadline_we_stop_waiting() {
		await Start();
		await saga.Handle(Quote("Aardvark"));

		(await Wait(29)).ShouldBeEmpty();
		var deadline = (await Wait(1)).ShouldHaveSingleItem();

		deadline.Completed.ShouldBeTrue();
		deadline.FindSentMessage<CompleteRound>().ShouldBe(new(roundId));
	}

	[Fact]
	public async Task The_same_insurers_second_answer_does_not_count() {
		await Start();

		await saga.Handle(Quote("Aardvark"));
		await saga.Handle(Quote("Aardvark"));

		(await saga.Handle(Quote("Aardvark"))).Completed.ShouldBeFalse();
	}

	private Task<Result> Start()
		=> saga.Handle(new GetQuotes(new(
			roundId,
			new("AB12CDE", "SEAT", "IBIZA", FuelType.Petrol, 2012, 1198, 2125),
			new("Ms", "Alex", "Example", new(1985, 6, 15), LicenceType.FullUk, 15),
			new(CoverType.Comprehensive, 5, new(2027, 1, 1))
		), InsurersAsked: 3));

	private Task<Result[]> Wait(int seconds)
		=> saga.AdvanceTime(
			TimeSpan.FromSeconds(seconds),
			cancellationToken: TestContext.Current.CancellationToken
		);

	private QuoteReceived Quote(string insurer) => new(roundId, insurer, "Q-1", 207.52m, 250);
}