namespace Cardinal.WebApp.Models;

public record PaymentSessionReply(
	string Id,
	string Status,
	string PaymentUrl,
	string? PaymentReference
);