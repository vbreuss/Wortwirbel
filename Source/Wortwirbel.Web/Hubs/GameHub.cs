using Microsoft.AspNetCore.SignalR;
using Testably.Abstractions;
using Wortwirbel.Web.Game;

namespace Wortwirbel.Web.Hubs;

public sealed record JoinResult(string? Code, string? PlayerId, JoinError? Error);

public sealed class GameHub(RoomRegistry rooms, ITimeSystem time) : Hub
{
	private const string RoomKey = "room";
	private const string PlayerKey = "player";

	/// <summary>Lets each browser measure how far its clock is off, so every round starts and ends at the same moment for everyone.</summary>
	public long ServerTime() => time.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

	public async Task<JoinResult> CreateRoom(string name, BoardLanguage language)
	{
		if (!Room.IsValidName(name))
		{
			return new JoinResult(null, null, JoinError.NameInvalid);
		}

		var room = rooms.Create(language);
		return await EnterAsync(room, room.Join(name, Context.ConnectionId));
	}

	public async Task<JoinResult> JoinRoom(string code, string name)
	{
		var room = rooms.Find(code);
		return room is null
			? new JoinResult(null, null, JoinError.NotFound)
			: await EnterAsync(room, room.Join(name, Context.ConnectionId));
	}

	public async Task<JoinResult> Rejoin(string code, string playerId)
	{
		var room = rooms.Find(code);
		var player = room?.Rejoin(playerId, Context.ConnectionId);
		return player is null
			? new JoinResult(null, null, JoinError.NotFound)
			: await EnterAsync(room!, new JoinOutcome(player, null));
	}

	public Task UpdateSettings(RoomSettings settings) => ActAsync((room, playerId) => room.UpdateSettings(playerId, settings));

	public Task StartRound() => ActAsync((room, playerId) => room.Start(playerId));

	public async Task<SubmitResult> SubmitWord(string word)
	{
		if (!TryGetPlayer(out var room, out var playerId))
		{
			return SubmitResult.NotRunning;
		}

		var result = room.Submit(playerId, word);
		if (result == SubmitResult.Accepted)
		{
			await rooms.PublishAsync(room);
		}

		return result;
	}

	public Task Vote(string word, bool reject) => ActAsync((room, playerId) => room.Vote(playerId, word, reject));

	public Task Ready(bool isReady) => ActAsync((room, playerId) => room.Ready(playerId, isReady));

	public Task OpenLobby() => ActAsync((room, playerId) => room.OpenLobby(playerId));

	public async Task Leave()
	{
		if (!TryGetPlayer(out var room, out var playerId))
		{
			return;
		}

		room.Leave(playerId);
		Context.Items.Clear();
		if (room.IsEmpty)
		{
			rooms.Remove(room);
		}
		else
		{
			await rooms.PublishAsync(room);
		}
	}

	public override async Task OnDisconnectedAsync(Exception? exception)
	{
		if (TryGetPlayer(out var room, out _))
		{
			room.Disconnect(Context.ConnectionId);
			await rooms.PublishAsync(room);
		}

		await base.OnDisconnectedAsync(exception);
	}

	private async Task<JoinResult> EnterAsync(Room room, JoinOutcome outcome)
	{
		if (outcome.Player is null)
		{
			return new JoinResult(null, null, outcome.Error);
		}

		Context.Items[RoomKey] = room;
		Context.Items[PlayerKey] = outcome.Player.Id;
		await rooms.PublishAsync(room);
		return new JoinResult(room.Code, outcome.Player.Id, null);
	}

	private async Task ActAsync(Func<Room, string, bool> action)
	{
		if (TryGetPlayer(out var room, out var playerId) && action(room, playerId))
		{
			await rooms.PublishAsync(room);
		}
	}

	private bool TryGetPlayer(out Room room, out string playerId)
	{
		room = (Context.Items.TryGetValue(RoomKey, out var r) ? r as Room : null)!;
		playerId = (Context.Items.TryGetValue(PlayerKey, out var p) ? p as string : null)!;
		return room is not null && playerId is not null;
	}
}
