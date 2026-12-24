namespace Cardinal.WebApp.Models;

// The parts we need of each external service's JSON replies. Bullfrog replies in XML, so it isn't
// here.

public record AardvarkPolicyReply(string PolicyNumber);

public record CapybaraTokenReply(string AccessToken);
public record CapybaraReply<T>(T Data);
public record CapybaraPolicy(string PolicyId);

public record PaymentSessionReply(
	string Id,
	string Status,
	string PaymentUrl,
	string? PaymentReference
);