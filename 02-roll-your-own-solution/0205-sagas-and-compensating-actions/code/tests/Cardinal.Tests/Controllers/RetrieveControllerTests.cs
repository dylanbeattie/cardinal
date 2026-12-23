using Cardinal.WebApp.Controllers;
using Cardinal.WebApp.Models;
using Microsoft.AspNetCore.Mvc;

namespace Cardinal.Tests.Controllers;

public sealed class RetrieveControllerTests : IDisposable {
	private readonly CardinalApp app = new();

	[Fact]
	public async Task A_customer_gets_a_link_to_their_quotes() {
		var round = app.SaveRound();

		(await Retrieve("Alex@Example.com")).ShouldBe("Sent");

		var (to, _, body) = app.Bus.Emails.ShouldHaveSingleItem();
		to.ShouldBe("Alex@Example.com");
		body.ShouldContain("SEAT IBIZA, AB12CDE");
		body.ShouldContain($"/quote/{round.QuoteRequestId}/quotes");
	}

	[Fact]
	public async Task Somebody_else_sees_the_same_page_and_gets_nothing() {
		app.SaveRound();

		(await Retrieve("sam@example.com")).ShouldBe("Sent");

		app.Bus.Emails.ShouldBeEmpty();
	}

	private async Task<string?> Retrieve(string email)
		=> (await app.CreateController<RetrieveController>().Index(new RetrieveForm { EmailAddress = email })).ShouldBeOfType<ViewResult>().ViewName;

	public void Dispose() => app.Dispose();
}