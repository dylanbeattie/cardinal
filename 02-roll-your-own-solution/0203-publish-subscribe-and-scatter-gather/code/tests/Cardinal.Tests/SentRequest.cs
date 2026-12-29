namespace Cardinal.Tests;

internal sealed record SentRequest(string Url, string? Authorization, string Body);