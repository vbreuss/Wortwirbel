using Wortwirbel.Web.Game;

namespace Wortwirbel.Web.Tests;

public class ScoringTests
{
	[Test]
	[Arguments("AUS", 1)]
	[Arguments("HAUS", 1)]
	[Arguments("HAUSE", 2)]
	[Arguments("HÄUSER", 3)]
	[Arguments("HAUSTÜR", 5)]
	[Arguments("HAUSTÜRE", 11)]
	public async Task Points_ShouldGrowWithLength(string word, int expected)
	{
		await That(Scoring.Points(word)).IsEqualTo(expected);
	}
}
