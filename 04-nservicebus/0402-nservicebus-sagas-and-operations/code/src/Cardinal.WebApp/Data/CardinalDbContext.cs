using Microsoft.EntityFrameworkCore;

namespace Cardinal.WebApp.Data;

public class CardinalDbContext(DbContextOptions<CardinalDbContext> options) : DbContext(options) {
	public DbSet<QuoteRequest> QuoteRequests => Set<QuoteRequest>();
	public DbSet<QuoteRound> QuoteRounds => Set<QuoteRound>();
	public DbSet<Quote> Quotes => Set<Quote>();
	public DbSet<Purchase> Purchases => Set<Purchase>();

	/// <summary>
	/// Finds a quote request. Anybody else who tries to lock it has to wait until we've finished.
	/// </summary>
	public Task<QuoteRequest?> LockQuoteRequestAsync(Guid id, CancellationToken cancel)
		=> QuoteRequests
			.FromSql($"""SELECT * FROM "QuoteRequests" WHERE "Id" = {id} FOR UPDATE""")
			.SingleOrDefaultAsync(cancel);

	/// <summary>
	/// Finds a purchase. Anybody else who tries to lock it has to wait until we've finished.
	/// </summary>
	public Task<Purchase?> LockPurchaseAsync(Guid id, CancellationToken cancel)
		=> Purchases
			.FromSql($"""SELECT * FROM "Purchases" WHERE "Id" = {id} FOR UPDATE""")
			.SingleOrDefaultAsync(cancel);
}