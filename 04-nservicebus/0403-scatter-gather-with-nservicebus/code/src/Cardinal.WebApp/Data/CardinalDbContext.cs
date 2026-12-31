using Microsoft.EntityFrameworkCore;

namespace Cardinal.WebApp.Data;

public class CardinalDbContext(DbContextOptions<CardinalDbContext> options) : DbContext(options) {
	public DbSet<QuoteRequest> QuoteRequests => Set<QuoteRequest>();
	public DbSet<QuoteRound> QuoteRounds => Set<QuoteRound>();
	public DbSet<Quote> Quotes => Set<Quote>();
	public DbSet<Purchase> Purchases => Set<Purchase>();
	public DbSet<ProcessedMessage> ProcessedMessages => Set<ProcessedMessage>();
	public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

	/// <summary>
	/// Finds a quote request. Anybody else who tries to lock it has to wait until we've finished.
	/// </summary>
	public Task<QuoteRequest?> LockQuoteRequestAsync(Guid id, CancellationToken cancel)
		=> QuoteRequests
			.FromSql($"""SELECT * FROM "QuoteRequests" WHERE "Id" = {id} FOR UPDATE""")
			.SingleOrDefaultAsync(cancel);

	/// <summary>
	/// Finds a round. Anybody else who tries to lock it has to wait until we've finished.
	/// </summary>
	public Task<QuoteRound?> LockRoundAsync(Guid id, CancellationToken cancel)
		=> QuoteRounds
			.FromSql($"""SELECT * FROM "QuoteRounds" WHERE "Id" = {id} FOR UPDATE""")
			.SingleOrDefaultAsync(cancel);
}