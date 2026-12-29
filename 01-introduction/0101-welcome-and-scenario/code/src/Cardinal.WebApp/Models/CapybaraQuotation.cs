namespace Cardinal.WebApp.Models;

public record CapybaraQuotation(
	string Id,
	CapybaraMoney? Premium,
	CapybaraMoney? Excess,
	CapybaraDecline? Decline
);