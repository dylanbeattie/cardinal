using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace Cardinal.WebApp.Email;

/// <summary>
/// Connects to the mail server, sends one message and disconnects, while the caller waits.
/// </summary>
public class MailKitMailSender(IConfiguration configuration) : IMailSender {
	public void Send(string to, string subject, string body) {
		var message = new MimeMessage {
			Subject = subject,
			Body = new TextPart("plain") { Text = body }
		};
		message.From.Add(new MailboxAddress("Cardinal", configuration["Mail:From"]!));
		message.To.Add(MailboxAddress.Parse(to));

		using var client = new SmtpClient();
		client.Connect(
			configuration["Mail:Host"]!,
			configuration.GetValue<int>("Mail:Port"),
			SecureSocketOptions.None
		);
		client.Send(new SendRequest(message));
		client.Disconnect(quit: true);
	}
}