namespace Cardinal.WebApp.Models;

public sealed record ErrorViewModel(int StatusCode, string RequestId, Exception? Exception);