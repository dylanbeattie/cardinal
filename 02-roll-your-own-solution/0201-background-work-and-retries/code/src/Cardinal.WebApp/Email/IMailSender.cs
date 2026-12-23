namespace Cardinal.WebApp.Email;

public interface IMailSender {
	void Send(string to, string subject, string body);
}