namespace Wortwirbel.Web.Game;

public enum BoardLanguage
{
	De,
	En,
}

/// <summary>The tiles a board is made of, weighted by how often each letter occurs in running text (per mille).</summary>
public static class Letters
{
	public const string Vowels = "AEIOUÄÖÜ";

	private static readonly (string Tile, int Weight)[] German =
	[
		("E", 174), ("N", 98), ("I", 76), ("S", 73), ("R", 70), ("A", 65), ("T", 62), ("D", 51), ("H", 48), ("U", 44),
		("L", 34), ("C", 31), ("G", 30), ("M", 25), ("O", 25), ("B", 19), ("W", 19), ("F", 17), ("K", 12), ("Z", 11),
		("P", 8), ("V", 7), ("Ü", 6), ("Ä", 5), ("Ö", 3), ("J", 3), ("Y", 1), ("X", 1), ("QU", 1),
	];

	private static readonly (string Tile, int Weight)[] English =
	[
		("E", 127), ("T", 91), ("A", 82), ("O", 75), ("I", 70), ("N", 67), ("S", 63), ("H", 61), ("R", 60), ("D", 43),
		("L", 40), ("C", 28), ("U", 28), ("M", 24), ("W", 24), ("F", 22), ("G", 20), ("Y", 20), ("P", 19), ("B", 15),
		("V", 10), ("K", 8), ("J", 2), ("X", 2), ("QU", 1), ("Z", 1),
	];

	public static IReadOnlyList<(string Tile, int Weight)> For(BoardLanguage language) =>
		language == BoardLanguage.De ? German : English;
}
