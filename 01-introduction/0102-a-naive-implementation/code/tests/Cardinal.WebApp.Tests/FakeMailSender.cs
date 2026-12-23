using Cardinal.WebApp.Email;

namespace Cardinal.WebApp.Tests;

/// <summary>Keeps emails instead of sending them.</summary>
internal sealed class FakeMailSender : IMailSender {
	public List<(string To, string Subject, string Body)> Sent { get; } = [];

	public void Send(string to, string subject, string body) {
		lock (Sent) Sent.Add((to, subject, body));
	}
}