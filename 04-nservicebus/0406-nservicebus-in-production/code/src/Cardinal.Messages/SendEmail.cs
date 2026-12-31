using NServiceBus;

namespace Cardinal.Messages;

public record SendEmail(string To, string Subject, string Body) : ICommand;