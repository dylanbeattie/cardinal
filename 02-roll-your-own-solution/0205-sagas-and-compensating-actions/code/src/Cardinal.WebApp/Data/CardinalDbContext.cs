using Microsoft.EntityFrameworkCore;

namespace Cardinal.WebApp.Data;

public class CardinalDbContext(DbContextOptions<CardinalDbContext> options) : DbContext(options) {
	public DbSet<QuoteRequest> QuoteRequests => Set<QuoteRequest>();
	public DbSet<QuoteRound> QuoteRounds => Set<QuoteRound>();
	public DbSet<Quote> Quotes => Set<Quote>();
	public DbSet<Purchase> Purchases => Set<Purchase>();
	public DbSet<ProcessedMessage> ProcessedMessages => Set<ProcessedMessage>();
	public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
}