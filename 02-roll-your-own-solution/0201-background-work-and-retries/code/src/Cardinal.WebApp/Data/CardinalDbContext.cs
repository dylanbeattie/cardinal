using Microsoft.EntityFrameworkCore;

namespace Cardinal.WebApp.Data;

public class CardinalDbContext(DbContextOptions<CardinalDbContext> options) : DbContext(options) {
	public DbSet<QuoteRequest> QuoteRequests => Set<QuoteRequest>();
	public DbSet<Quote> Quotes => Set<Quote>();
}