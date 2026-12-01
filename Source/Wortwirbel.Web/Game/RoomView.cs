namespace Wortwirbel.Web.Game;

/// <summary>What one player's browser gets after every change. Times are Unix milliseconds on the server's clock.</summary>
public sealed record RoomView(
	string Code,
	Phase Phase,
	RoomSettings Settings,
	int Round,
	string MyId,
	PlayerView[] Players,
	BoardView? Board,
	long? StartsAt,
	long? EndsAt,
	string[] MyWords,
	ReviewWord[]? Review);

public sealed record PlayerView(string Id, string Name, int Color, bool Connected, bool Ready, bool Host, int WordCount, int RoundPoints, int Total);

public sealed record BoardView(int Size, IReadOnlyList<string> Tiles);

public sealed record ReviewWord(string Word, int Points, string[] FoundBy, bool Shared, string[] RejectedBy, bool Rejected);
