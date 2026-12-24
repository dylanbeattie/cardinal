using Cardinal.Messages;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace Cardinal.EmailService;

public class SendEmailHandler(IConfiguration configuration) : IHandleMessages<SendEmail> {
	public async Task Handle(SendEmail command, IMessageHandlerContext context) {
		var cancel = context.CancellationToken;
		var message = new MimeMessage {
			Subject = command.Subject,
			Body = new TextPart("plain") { Text = command.Body }
		};
		message.From.Add(new MailboxAddress("Cardinal", configuration["Mail:From"]!));
		message.To.Add(MailboxAddress.Parse(command.To));

		await using var client = new SmtpClient();
		await client.ConnectAsync(
			configuration["Mail:Host"]!,
			configuration.GetValue<int>("Mail:Port"),
			SecureSocketOptions.None,
			cancel
		);
		await client.SendAsync(new SendRequest(message), cancel);
		await client.DisconnectAsync(quit: true, cancel);
	}
}