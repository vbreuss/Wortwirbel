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
}
