namespace Wortwirbel.Web.Game;

/// <summary>A square grid of letter tiles, read row by row.</summary>
public sealed class Board(int size, IReadOnlyList<string> tiles)
{
	public int Size { get; } = size;

	public IReadOnlyList<string> Tiles { get; } = tiles;

	/// <summary>Draws weighted tiles until the board has a playable share of vowels and no letter more than <c>size - 1</c> times.</summary>
	public static Board Generate(int size, BoardLanguage language, Random random)
	{
		var letters = Letters.For(language);
		var total = letters.Sum(letter => letter.Weight);
		while (true)
		{
			var tiles = Enumerable.Range(0, size * size).Select(_ => Pick(letters, total, random)).ToArray();
			var vowels = tiles.Count(tile => Letters.Vowels.Contains(tile[0]));
			if (vowels * 4 >= tiles.Length && vowels * 2 <= tiles.Length && tiles.CountBy(tile => tile).All(group => group.Value < size))
			{
				return new Board(size, tiles);
			}
		}
	}

	/// <summary>Whether <paramref name="word" /> can be traced through neighbouring tiles (also diagonally), using each tile at most once.</summary>
	public bool CanForm(string word)
	{
		var used = new bool[Tiles.Count];
		return word.Length > 0 && Enumerable.Range(0, Tiles.Count).Any(tile => Trace(word, 0, tile, used));
	}

	private bool Trace(string word, int at, int tile, bool[] used)
	{
		if (used[tile] || !word.AsSpan(at).StartsWith(Tiles[tile]))
		{
			return false;
		}

		var next = at + Tiles[tile].Length;
		if (next == word.Length)
		{
			return true;
		}

		used[tile] = true;
		var found = Neighbours(tile).Any(neighbour => Trace(word, next, neighbour, used));
		used[tile] = false;
		return found;
	}

	private IEnumerable<int> Neighbours(int tile)
	{
		var (row, column) = Math.DivRem(tile, Size);
		for (var r = Math.Max(0, row - 1); r <= Math.Min(Size - 1, row + 1); r++)
		{
			for (var c = Math.Max(0, column - 1); c <= Math.Min(Size - 1, column + 1); c++)
			{
				if (r != row || c != column)
				{
					yield return r * Size + c;
				}
			}
		}
	}

	private static string Pick(IReadOnlyList<(string Tile, int Weight)> letters, int total, Random random)
	{
		var roll = random.Next(total);
		foreach (var (tile, weight) in letters)
		{
			if (roll < weight)
			{
				return tile;
			}

			roll -= weight;
		}

		throw new InvalidOperationException("The weights must add up to the total.");
	}
}
