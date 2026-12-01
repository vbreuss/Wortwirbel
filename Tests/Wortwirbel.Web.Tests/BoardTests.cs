using Wortwirbel.Web.Game;

namespace Wortwirbel.Web.Tests;

public class BoardTests
{
	private static readonly Board Sample = new(4,
	[
		"H", "A", "U", "S",
		"E", "QU", "T", "R",
		"N", "I", "E", "M",
		"Ü", "B", "L", "D",
	]);

	[Test]
	[Arguments("HAUS")]
	[Arguments("HEN")]
	[Arguments("HAQU")]
	[Arguments("QUIET")]
	[Arguments("ÜNI")]
	public async Task CanForm_WithPathThroughNeighbours_ShouldBeTrue(string word)
	{
		await That(Sample.CanForm(word)).IsTrue();
	}

	[Test]
	[Arguments("HAH")]
	[Arguments("HUS")]
	[Arguments("HAQ")]
	[Arguments("")]
	public async Task CanForm_WithoutValidPath_ShouldBeFalse(string word)
	{
		await That(Sample.CanForm(word)).IsFalse()
			.Because("a tile may be used only once, only neighbours connect, and the QU tile can't be split");
	}

	[Test]
	[Arguments(4, BoardLanguage.De)]
	[Arguments(5, BoardLanguage.En)]
	public async Task Generate_ShouldBePlayable(int size, BoardLanguage language)
	{
		var random = new Random(42);
		for (var i = 0; i < 200; i++)
		{
			var board = Board.Generate(size, language, random);
			var vowels = board.Tiles.Count(tile => Letters.Vowels.Contains(tile[0]));

			await That(board.Tiles).HasCount(size * size);
			await That(vowels).IsBetween(size * size / 4).And(size * size / 2);
			await That(board.Tiles.CountBy(tile => tile).Max(group => group.Value)).IsLessThan(size);
		}
	}

	[Test]
	[Arguments(BoardLanguage.De)]
	[Arguments(BoardLanguage.En)]
	public async Task Generate_ShouldUseNoUmlautsAndQOnlyAsQu(BoardLanguage language)
	{
		var random = new Random(7);
		var tiles = Enumerable.Range(0, 500).SelectMany(_ => Board.Generate(5, language, random).Tiles).ToHashSet();

		await That(tiles).DoesNotContain("Ä").And.DoesNotContain("Ö").And.DoesNotContain("Ü")
			.Because("umlauts are spelled AE, OE and UE, as on word-game dice");
		await That(tiles).DoesNotContain("Q").Because("a Q alone almost never makes a word");
	}
}
