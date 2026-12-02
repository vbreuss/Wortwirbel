using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;
using Testably.Abstractions;
using Wortwirbel.Web.Game;

namespace Wortwirbel.Web.Hubs;

/// <summary>Keeps the rooms in memory: a restart of the app ends every running game.</summary>
public sealed class RoomRegistry(IHubContext<GameHub> hub, ITimeSystem time, IConfiguration configuration)
{
	private readonly TimeSpan? roundLength = configuration.GetValue<int?>("RoundSeconds") is { } seconds ? TimeSpan.FromSeconds(seconds) : null;
	private const string CodeLetters = "ABCDEFGHJKLMNPQRSTUVWXYZ";
	private static readonly TimeSpan AbandonedAfter = TimeSpan.FromHours(1);
	private readonly ConcurrentDictionary<string, Room> rooms = new();

	public Room Create(BoardLanguage language)
	{
		foreach (var abandoned in rooms.Values.Where(room => room.IsAbandoned(AbandonedAfter)))
		{
			rooms.TryRemove(abandoned.Code, out _);
		}

		while (true)
		{
			var code = string.Concat(Enumerable.Range(0, 4).Select(_ => CodeLetters[Random.Shared.Next(CodeLetters.Length)]));
			var room = new Room(code, language, time, Random.Shared, changed => _ = PublishAsync(changed), roundLength);
			if (rooms.TryAdd(code, room))
			{
				return room;
			}
		}
	}

	public Room? Find(string code) => rooms.GetValueOrDefault(code.Trim().ToUpperInvariant());

	public void Remove(Room room) => rooms.TryRemove(room.Code, out _);

	public async Task PublishAsync(Room room)
	{
		foreach (var (connectionId, view) in room.Views())
		{
			await hub.Clients.Client(connectionId).SendAsync("state", view);
		}
	}
}
