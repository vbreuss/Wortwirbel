namespace Wortwirbel.Web.Tests;

public class PageTests
{
	[Test]
	public async Task StartPage_ShouldLoadSignalRFromOwnServer()
	{
		await using var factory = new TestFactory();
		var client = factory.CreateClient();

		var page = await client.GetStringAsync("/");
		var script = await client.GetAsync("/lib/signalr/signalr.min.js");

		await That(page).Contains("<title>Wortwirbel</title>");
		await That(page).DoesNotContain("https://").Because("the page must not load anything from other hosts");
		await That(script.IsSuccessStatusCode).IsTrue();
	}

	[Test]
	public async Task Scripts_ShouldBeCheckedForUpdatesOnEveryLoad()
	{
		await using var factory = new TestFactory();
		var client = factory.CreateClient();

		var script = await client.GetAsync("/js/board.js");

		await That(script.Headers.CacheControl?.NoCache).IsTrue()
			.Because("after a deploy, a cached old script next to a new one breaks the page");
	}

	[Test]
	public async Task StartPage_ShouldLinkToLegalNotice()
	{
		await using var factory = new TestFactory();
		var client = factory.CreateClient();

		var page = await client.GetStringAsync("/");
		var legal = await client.GetStringAsync("/impressum.html");

		await That(page).Contains("href=\"impressum.html\"").Because("Austrian law requires the legal notice to be easy to reach");
		await That(legal).Contains("§ 5 E-Commerce-Gesetz").And.Contains("§ 25 Mediengesetz");
	}
}
