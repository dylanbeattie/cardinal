using Cardinal.Messages;

namespace Cardinal.WebApp.Quotes;

/// <summary>Asks the insurers for quotes, and decides when we've waited long enough.</summary>
public class QuotesSaga(IConfiguration configuration) : Saga<QuotesSagaData>,
	IAmStartedByMessages<GetQuotes>,
	IHandleMessages<QuoteReceived>,
	IHandleMessages<QuoteDeclined>,
	IHandleTimeouts<QuotesDeadline> {

	protected override void ConfigureHowToFindSaga(SagaPropertyMapper<QuotesSagaData> mapper)
		=> mapper.MapSaga(saga => saga.RoundId)
			.ToMessage<GetQuotes>(message => message.Details.RoundId)
			.ToMessage<QuoteReceived>(message => message.RoundId)
			.ToMessage<QuoteDeclined>(message => message.RoundId);

	public async Task Handle(GetQuotes message, IMessageHandlerContext context) {
		Data.InsurersAsked = message.InsurersAsked;
		await context.Publish(message.Details);
		var seconds = configuration.GetValue("Quotes:DeadlineSeconds", 30);
		await RequestTimeout<QuotesDeadline>(context, TimeSpan.FromSeconds(seconds));
	}

	public Task Handle(QuoteReceived message, IMessageHandlerContext context)
		=> AddAnswerAsync(message.Insurer, context);

	public Task Handle(QuoteDeclined message, IMessageHandlerContext context)
		=> AddAnswerAsync(message.Insurer, context);

	public Task Timeout(QuotesDeadline timeout, IMessageHandlerContext context)
		=> FinishAsync(context);

	private async Task AddAnswerAsync(string insurer, IMessageHandlerContext context) {
		if (!Data.Answered.Contains(insurer)) Data.Answered.Add(insurer);
		if (Data.Answered.Count >= Data.InsurersAsked) await FinishAsync(context);
	}

	private async Task FinishAsync(IMessageHandlerContext context) {
		await context.SendLocal(new CompleteRound(Data.RoundId));
		MarkAsComplete();
	}
}

public class QuotesSagaData : ContainSagaData {
	public Guid RoundId { get; set; }
	public int InsurersAsked { get; set; }
	public List<string> Answered { get; set; } = [];
}

public record QuotesDeadline;