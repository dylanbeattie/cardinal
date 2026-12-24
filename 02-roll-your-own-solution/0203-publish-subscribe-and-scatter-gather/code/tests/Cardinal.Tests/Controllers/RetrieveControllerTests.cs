using Cardinal.WebApp.Controllers;
using Cardinal.WebApp.Models;
using Microsoft.AspNetCore.Mvc;

namespace Cardinal.Tests.Controllers;

public sealed class RetrieveControllerTests : IDisposable {
	private readonly CardinalApp app = new();

	[Fact]
	public void A_customer_gets_a_link_to_their_quotes() {
		var round = app.SaveRound();

		Retrieve("Alex@Example.com").ShouldBe("Sent");

		var (to, _, body) = app.Mail.Sent.ShouldHaveSingleItem();
		to.ShouldBe("Alex@Example.com");
		body.ShouldContain("SEAT IBIZA, AB12CDE");
		body.ShouldContain($"/quote/{round.QuoteRequestId}/quotes");
	}

	[Fact]
	public void Somebody_else_sees_the_same_page_and_gets_nothing() {
		app.SaveRound();

		Retrieve("sam@example.com").ShouldBe("Sent");

		app.Mail.Sent.ShouldBeEmpty();
	}

	private string? Retrieve(string email)
		=> app.CreateController<RetrieveController>()
			.Index(new RetrieveForm { EmailAddress = email })
			.ShouldBeOfType<ViewResult>().ViewName;

	public void Dispose() => app.Dispose();
}