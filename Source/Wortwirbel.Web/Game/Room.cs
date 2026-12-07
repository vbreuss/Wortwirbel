using Testably.Abstractions;
using ITimer = Testably.Abstractions.TimeSystem.ITimer;

namespace Wortwirbel.Web.Game;

public enum Phase
{
	Lobby,
	Playing,
	Review,
}

public enum SubmitResult
{
	Accepted,
	TooShort,
	Duplicate,
	NotOnBoard,
	NotRunning,
}

public enum JoinError
{
	NameInvalid,
	NameTaken,
	Full,
	NotFound,
}

public sealed record RoomSettings(BoardLanguage Language, int Size, int MinLength, int Seconds)
{
	public static readonly RoomSettings Default = new(BoardLanguage.De, 4, 3, 180);

	public bool IsValid => Size is 4 or 5 && MinLength is 3 or 4 && Seconds is 120 or 180 or 240;
}

public sealed class Player(string id, string name, int color)
{
	public string Id { get; } = id;

	public string Name { get; } = name;

	/// <summary>Stays the same for the whole visit, so the others recognise a player after a reconnect or when someone else leaves.</summary>
	public int Color { get; } = color;

	/// <summary>Every open tab or device of this player, so all of them stay up to date.</summary>
	public HashSet<string> Connections { get; } = [];

	public bool IsConnected => Connections.Count > 0;

	public int Total { get; set; }

	public List<string> Words { get; } = [];
}

public readonly record struct JoinOutcome(Player? Player, JoinError? Error);

/// <summary>
///     One group of friends: a lobby where the host picks the settings, rounds with the same board for everyone,
///     and a review where shared words are struck and everyone votes on the words they doubt.
/// </summary>
/// <remarks>The host is always the earliest player who is still connected, so a room never waits for someone who dropped out.</remarks>
/// <param name="roundLength">Replaces the round length from the settings, so a round can be played through quickly in local tests.</param>
public sealed class Room(string code, BoardLanguage language, ITimeSystem time, Random random, Action<Room> changed, TimeSpan? roundLength = null)
{
	public const int MaxPlayers = 8;
	public const int MaxNameLength = 20;

	/// <summary>Gives every player time to look up from the call before the letters appear.</summary>
	public static readonly TimeSpan Countdown = TimeSpan.FromSeconds(5);

	/// <summary>Accepts words that were sent just before the end but arrive a little late.</summary>
	public static readonly TimeSpan Grace = TimeSpan.FromSeconds(2);

	private readonly Lock gate = new();
	private readonly List<Player> players = [];
	private readonly Dictionary<string, HashSet<string>> rejects = [];
	private readonly HashSet<string> ready = [];
	private readonly Dictionary<string, int> totalsOfLeft = new(StringComparer.OrdinalIgnoreCase);
	private DateTimeOffset lastActivity = time.DateTimeOffset.UtcNow;
	private ITimer? timer;

	public string Code { get; } = code;

	public RoomSettings Settings { get; private set; } = RoomSettings.Default with { Language = language };

	public Phase Phase { get; private set; }

	public Board? Board { get; private set; }

	public DateTimeOffset StartsAt { get; private set; }

	public DateTimeOffset EndsAt { get; private set; }

	public int Round { get; private set; }

	public bool IsEmpty
	{
		get
		{
			lock (gate)
			{
				return players.Count == 0;
			}
		}
	}

	private Player? Host => players.FirstOrDefault(player => player.IsConnected);

	public static bool IsValidName(string name) => name.Trim().Length is > 0 and <= MaxNameLength;

	public JoinOutcome Join(string name, string connectionId)
	{
		name = name.Trim();
		lock (gate)
		{
			if (!IsValidName(name))
			{
				return new JoinOutcome(null, JoinError.NameInvalid);
			}

			if (players.Any(player => string.Equals(player.Name, name, StringComparison.OrdinalIgnoreCase)))
			{
				return new JoinOutcome(null, JoinError.NameTaken);
			}

			if (players.Count >= MaxPlayers)
			{
				return new JoinOutcome(null, JoinError.Full);
			}

			var color = Enumerable.Range(0, MaxPlayers).First(free => players.All(player => player.Color != free));
			var joined = new Player(Guid.NewGuid().ToString("N"), name, color);
			if (totalsOfLeft.Remove(name, out var total))
			{
				joined.Total = total;
			}

			joined.Connections.Add(connectionId);
			players.Add(joined);
			lastActivity = time.DateTimeOffset.UtcNow;
			return new JoinOutcome(joined, null);
		}
	}

	public Player? Rejoin(string playerId, string connectionId)
	{
		lock (gate)
		{
			var player = Find(playerId);
			if (player is not null)
			{
				player.Connections.Add(connectionId);
				lastActivity = time.DateTimeOffset.UtcNow;
			}

			return player;
		}
	}

	public void Disconnect(string connectionId)
	{
		lock (gate)
		{
			foreach (var player in players)
			{
				player.Connections.Remove(connectionId);
			}

			lastActivity = time.DateTimeOffset.UtcNow;
			ContinueWhenAllReady();
		}
	}

	public void Leave(string playerId)
	{
		lock (gate)
		{
			if (Find(playerId) is { } leaving)
			{
				totalsOfLeft[leaving.Name] = leaving.Total;
				players.Remove(leaving);
			}

			ready.Remove(playerId);
			foreach (var voters in rejects.Values)
			{
				voters.Remove(playerId);
			}

			ContinueWhenAllReady();
		}
	}

	public bool IsAbandoned(TimeSpan after)
	{
		lock (gate)
		{
			return players.All(player => !player.IsConnected) && time.DateTimeOffset.UtcNow - lastActivity > after;
		}
	}

	public bool UpdateSettings(string playerId, RoomSettings settings)
	{
		lock (gate)
		{
			if (Phase != Phase.Lobby || Host?.Id != playerId || !settings.IsValid)
			{
				return false;
			}

			Settings = settings;
			return true;
		}
	}

	public bool Start(string playerId)
	{
		lock (gate)
		{
			if (Phase != Phase.Lobby || Host?.Id != playerId)
			{
				return false;
			}

			Begin();
			return true;
		}
	}

	/// <summary>The board has no umlauts, so a word typed with them is spelled the way it can be traced.</summary>
	public static string Normalize(string word) => word.Trim().ToUpperInvariant()
		.Replace("Ä", "AE").Replace("Ö", "OE").Replace("Ü", "UE").Replace("ß", "SS").Replace("ẞ", "SS");

	public SubmitResult Submit(string playerId, string word)
	{
		word = Normalize(word);
		lock (gate)
		{
			var player = Find(playerId);
			var now = time.DateTimeOffset.UtcNow;
			if (player is null || Phase != Phase.Playing || now < StartsAt || now > EndsAt + Grace)
			{
				return SubmitResult.NotRunning;
			}

			if (word.Length < Settings.MinLength)
			{
				return SubmitResult.TooShort;
			}

			if (player.Words.Contains(word))
			{
				return SubmitResult.Duplicate;
			}

			if (!Board!.CanForm(word))
			{
				return SubmitResult.NotOnBoard;
			}

			player.Words.Add(word);
			return SubmitResult.Accepted;
		}
	}

	public bool Vote(string playerId, string word, bool reject)
	{
		lock (gate)
		{
			if (Phase != Phase.Review || Find(playerId) is null || !players.Any(player => player.Words.Contains(word)))
			{
				return false;
			}

			if (!reject)
			{
				return rejects.TryGetValue(word, out var voters) && voters.Remove(playerId);
			}

			if (!rejects.TryGetValue(word, out var rejecters))
			{
				rejects[word] = rejecters = [];
			}

			return rejecters.Add(playerId);
		}
	}

	/// <summary>The next round starts as soon as every connected player agreed, so nobody is rushed out of the discussion.</summary>
	public bool Ready(string playerId, bool isReady)
	{
		lock (gate)
		{
			if (Phase != Phase.Review || Find(playerId) is null)
			{
				return false;
			}

			var updated = isReady ? ready.Add(playerId) : ready.Remove(playerId);
			ContinueWhenAllReady();
			return updated;
		}
	}

	/// <summary>Lets the host change the settings between rounds.</summary>
	public bool OpenLobby(string playerId)
	{
		lock (gate)
		{
			if (Phase != Phase.Review || Host?.Id != playerId)
			{
				return false;
			}

			AddRoundPoints();
			Board = null;
			Phase = Phase.Lobby;
			return true;
		}
	}

	/// <summary>The view of the room for every connected player, since each of them may only see their own words while playing.</summary>
	public IReadOnlyList<(string ConnectionId, RoomView View)> Views()
	{
		lock (gate)
		{
			return players
				.SelectMany(player => player.Connections.Select(connectionId => (connectionId, ViewFor(player))))
				.ToList();
		}
	}

	private void End(int round)
	{
		lock (gate)
		{
			if (Phase != Phase.Playing || Round != round)
			{
				return;
			}

			Phase = Phase.Review;
		}

		changed(this);
	}

	private void ContinueWhenAllReady()
	{
		var connected = players.Where(player => player.IsConnected).ToList();
		if (Phase == Phase.Review && connected.Count > 0 && connected.All(player => ready.Contains(player.Id)))
		{
			AddRoundPoints();
			Begin();
		}
	}

	private void AddRoundPoints()
	{
		var points = RoundPoints();
		foreach (var player in players)
		{
			player.Total += points[player.Id];
			player.Words.Clear();
		}

		rejects.Clear();
		ready.Clear();
	}

	private void Begin()
	{
		var now = time.DateTimeOffset.UtcNow;
		Board = Board.Generate(Settings.Size, Settings.Language, random);
		StartsAt = now + Countdown;
		EndsAt = StartsAt + (roundLength ?? TimeSpan.FromSeconds(Settings.Seconds));
		Round++;
		Phase = Phase.Playing;
		foreach (var player in players)
		{
			player.Words.Clear();
		}

		rejects.Clear();
		ready.Clear();
		var round = Round;
		timer?.Dispose();
		timer = time.Timer.New(_ => End(round), null, EndsAt + Grace - now, Timeout.InfiniteTimeSpan);
	}

	private Player? Find(string playerId) => players.Find(player => player.Id == playerId);

	private bool IsShared(string word) => players.Count(player => player.Words.Contains(word)) > 1;

	private string[] RejectedBy(string word) => rejects.TryGetValue(word, out var voters) ? voters.ToArray() : [];

	/// <summary>
	///     The finder can take their own word back. Otherwise only the players who didn't find it decide,
	///     so with two players one vote is enough.
	/// </summary>
	private bool IsRejected(string word)
	{
		var rejecters = RejectedBy(word);
		var finders = players.Where(player => player.Words.Contains(word)).Select(player => player.Id).ToHashSet();
		var others = players.Count(player => player.IsConnected && !finders.Contains(player.Id));
		return rejecters.Any(finders.Contains) || rejecters.Count(id => !finders.Contains(id)) * 2 > others;
	}

	private Dictionary<string, int> RoundPoints() => players.ToDictionary(
		player => player.Id,
		player => player.Words.Where(word => !IsShared(word) && !IsRejected(word)).Sum(Scoring.Points));

	private RoomView ViewFor(Player me)
	{
		var points = Phase == Phase.Review ? RoundPoints() : null;
		var host = Host;
		return new RoomView(
			Code,
			Phase,
			Settings,
			Round,
			me.Id,
			players.Select(player => new PlayerView(
				player.Id,
				player.Name,
				player.Color,
				player.IsConnected,
				ready.Contains(player.Id),
				player == host,
				player.Words.Count,
				points?[player.Id] ?? 0,
				player.Total + (points?[player.Id] ?? 0))).ToArray(),
			Phase == Phase.Lobby ? null : new BoardView(Board!.Size, Board.Tiles),
			Phase == Phase.Lobby ? null : StartsAt.ToUnixTimeMilliseconds(),
			Phase == Phase.Lobby ? null : EndsAt.ToUnixTimeMilliseconds(),
			me.Words.ToArray(),
			points is null ? null : players
				.SelectMany(player => player.Words)
				.Distinct()
				.Order(StringComparer.Ordinal)
				.Select(word => new ReviewWord(
					word,
					Scoring.Points(word),
					players.Where(player => player.Words.Contains(word)).Select(player => player.Id).ToArray(),
					IsShared(word),
					RejectedBy(word),
					IsRejected(word)))
				.ToArray());
	}
}
