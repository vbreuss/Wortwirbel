using Microsoft.AspNetCore.SignalR.Client;
using Wortwirbel.Web.Game;
using Wortwirbel.Web.Hubs;

namespace Wortwirbel.Web.Tests;

public class GameHubTests
{
	[Test]
	public async Task Round_WithTwoPlayers_ShouldEndInSharedReview()
	{
		await using var factory = new TestFactory();
		await using var anna = await factory.ConnectAsync();
		await using var ben = await factory.ConnectAsync();
		var created = await anna.Connection.InvokeAsync<JoinResult>("CreateRoom", "Anna", BoardLanguage.En);
		var joined = await ben.Connection.InvokeAsync<JoinResult>("JoinRoom", created.Code!.ToLowerInvariant(), "Ben");

		await anna.Connection.InvokeAsync("StartRound");
		var playing = await ben.WaitForAsync(view => view.Phase == Phase.Playing);
		factory.Time.TimeProvider.AdvanceBy(Room.Countdown);
		var tiles = playing.Board!.Tiles;
		var shared = tiles[0] + tiles[1] + tiles[2];
		var own = shared + tiles[3];
		var annaShared = await anna.Connection.InvokeAsync<SubmitResult>("SubmitWord", shared);
		await anna.Connection.InvokeAsync<SubmitResult>("SubmitWord", own);
		await ben.Connection.InvokeAsync<SubmitResult>("SubmitWord", shared.ToLowerInvariant());
		factory.Time.TimeProvider.AdvanceBy(TimeSpan.FromSeconds(playing.Settings.Seconds) + Room.Grace);
		var review = await ben.WaitForAsync(view => view.Phase == Phase.Review);

		await That(joined.Error).IsNull().Because("room codes are typed in any case");
		await That(playing.Settings.Language).IsEqualTo(BoardLanguage.En);
		await That(annaShared).IsEqualTo(SubmitResult.Accepted);
		await That(review.Review!.Single(word => word.Word == shared).Shared).IsTrue();
		await That(review.Players.Single(player => player.Name == "Anna").RoundPoints).IsEqualTo(Scoring.Points(own));
		await That(review.Players.Single(player => player.Name == "Ben").RoundPoints).IsEqualTo(0);
	}

	[Test]
	public async Task JoinRoom_WithUnknownCode_ShouldFail()
	{
		await using var factory = new TestFactory();
		await using var anna = await factory.ConnectAsync();

		var result = await anna.Connection.InvokeAsync<JoinResult>("JoinRoom", "ZZZZ", "Anna");

		await That(result.Error).IsEqualTo(JoinError.NotFound);
	}

	[Test]
	public async Task Rejoin_AfterLostConnection_ShouldKeepWordsAndHost()
	{
		await using var factory = new TestFactory();
		var first = await factory.ConnectAsync();
		var created = await first.Connection.InvokeAsync<JoinResult>("CreateRoom", "Anna", BoardLanguage.De);
		await first.Connection.InvokeAsync("StartRound");
		var playing = await first.WaitForAsync(view => view.Phase == Phase.Playing);
		factory.Time.TimeProvider.AdvanceBy(Room.Countdown);
		var word = playing.Board!.Tiles[0] + playing.Board.Tiles[1] + playing.Board.Tiles[2];
		await first.Connection.InvokeAsync<SubmitResult>("SubmitWord", word);
		await first.DisposeAsync();

		await using var second = await factory.ConnectAsync();
		var rejoined = await second.Connection.InvokeAsync<JoinResult>("Rejoin", created.Code, created.PlayerId);
		var view = await second.WaitForAsync(view => view.Phase == Phase.Playing);

		await That(rejoined.Error).IsNull();
		await That(view.MyWords).IsEqualTo([word]).Because("a reload during a round must not lose the words found so far");
		await That(view.Players.Single().Host).IsTrue();
	}

	[Test]
	public async Task ServerTime_ShouldReturnServerClockInUnixMilliseconds()
	{
		await using var factory = new TestFactory();
		factory.Time.TimeProvider.SetTo(new DateTime(2026, 12, 1, 20, 15, 0, DateTimeKind.Utc));
		await using var anna = await factory.ConnectAsync();

		var serverTime = await anna.Connection.InvokeAsync<long>("ServerTime");

		await That(serverTime).IsEqualTo(new DateTimeOffset(2026, 12, 1, 20, 15, 0, TimeSpan.Zero).ToUnixTimeMilliseconds());
	}
}
