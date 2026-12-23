using Cardinal.WebApp.Email;

namespace Cardinal.WebApp.Tests;

/// <summary>Keeps emails instead of sending them.</summary>
internal sealed class FakeMailSender : IMailSender {
	public List<(string To, string Subject, string Body)> Sent { get; } = [];

	/// <summary>Set this to make every email fail.</summary>
	public bool IsDown { get; set; }

	public void Send(string to, string subject, string body) {
		if (IsDown) throw new IOException("The mail server is down.");
		lock (Sent) Sent.Add((to, subject, body));
	}
}