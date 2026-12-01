namespace Wortwirbel.Web.Game;

public static class Scoring
{
	public static int Points(string word) => word.Length switch
	{
		<= 4 => 1,
		5 => 2,
		6 => 3,
		7 => 5,
		_ => 11,
	};
}
