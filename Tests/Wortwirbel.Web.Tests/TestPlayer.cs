using Microsoft.AspNetCore.SignalR.Client;
using Wortwirbel.Web.Game;

namespace Wortwirbel.Web.Tests;

/// <summary>One browser: remembers the last room state the server sent to it.</summary>
public sealed class TestPlayer : IAsyncDisposable
{
	private readonly Lock gate = new();
	private RoomView? latest;

	public TestPlayer(HubConnection connection)
	{
		Connection = connection;
		connection.On<RoomView>("state", view =>
		{
			lock (gate)
			{
				latest = view;
			}
		});
	}

	public HubConnection Connection { get; }

	public async Task<RoomView> WaitForAsync(Func<RoomView, bool> condition)
	{
		var deadline = DateTime.UtcNow.AddSeconds(10);
		while (DateTime.UtcNow < deadline)
		{
			lock (gate)
			{
				if (latest is not null && condition(latest))
				{
					return latest;
				}
			}

			await Task.Delay(20);
		}

		throw new TimeoutException("The server never sent the expected state.");
	}

	public ValueTask DisposeAsync() => Connection.DisposeAsync();
}
