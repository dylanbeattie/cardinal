namespace Cardinal.WebApp.Models;

/// <summary>The parts we need of the payment service's reply when we create a session.</summary>
public record PaymentSessionReply(string Id, string PaymentUrl);