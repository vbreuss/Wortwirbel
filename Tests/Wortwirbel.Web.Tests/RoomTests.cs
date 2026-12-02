using Testably.Abstractions.Testing;
using Wortwirbel.Web.Game;

namespace Wortwirbel.Web.Tests;

public class RoomTests
{
	private readonly MockTimeSystem time = new(options => options.DisableAutoAdvance());
	private readonly List<Room> changes = [];
	private readonly Room room;

	public RoomTests()
	{
		room = new Room("ABCD", BoardLanguage.De, time, new Random(1), changes.Add);
	}

	[Test]
	public async Task Join_WithNameAlreadyInRoom_ShouldFail()
	{
		Join("Anna");

		var outcome = room.Join(" anna ", "other");

		await That(outcome.Error).IsEqualTo(JoinError.NameTaken).Because("names must tell players apart in the review");
	}

	[Test]
	[Arguments("")]
	[Arguments("   ")]
	[Arguments("ABCDEFGHIJKLMNOPQRSTU")]
	public async Task Join_WithInvalidName_ShouldFail(string name)
	{
		var outcome = room.Join(name, "connection");

		await That(outcome.Error).IsEqualTo(JoinError.NameInvalid);
	}

	[Test]
	public async Task Join_WhenFull_ShouldFail()
	{
		for (var i = 0; i < Room.MaxPlayers; i++)
		{
			Join("Player" + i);
		}

		var outcome = room.Join("Late", "late");

		await That(outcome.Error).IsEqualTo(JoinError.Full);
	}

	[Test]
	public async Task Join_AfterSomeoneLeft_ShouldKeepColorsAndReuseTheFreeOne()
	{
		var anna = Join("Anna");
		var ben = Join("Ben");
		var cleo = Join("Cleo");

		room.Leave(ben);
		room.Disconnect("connection-Anna");
		room.Rejoin(anna, "anna-again");
		var dan = Join("Dan");
		var colors = ViewOf(cleo).Players.ToDictionary(player => player.Id, player => player.Color);

		await That(colors[anna]).IsEqualTo(0);
		await That(colors[cleo]).IsEqualTo(2).Because("a player must keep their color when someone before them leaves");
		await That(colors[dan]).IsEqualTo(1).Because("a newcomer takes the color that became free");
	}

	[Test]
	public async Task Join_AfterLeavingWithSameName_ShouldRestoreTotal()
	{
		var anna = Join("Anna");
		var ben = Join("Ben");
		StartRound(anna);
		var word = Word(0, 1, 2, 3);
		room.Submit(ben, word);
		EndRound();
		room.OpenLobby(anna);

		room.Leave(ben);
		var returned = room.Join(" ben ", "ben-again").Player!;

		await That(returned.Total).IsEqualTo(Scoring.Points(word)).Because("a player who left and comes back must not lose their points");
	}

	[Test]
	public async Task Start_ByPlayerWhoIsNotHost_ShouldBeIgnored()
	{
		Join("Anna");
		var ben = Join("Ben");

		var started = room.Start(ben);

		await That(started).IsFalse();
		await That(room.Phase).IsEqualTo(Phase.Lobby);
	}

	[Test]
	public async Task Host_WhenDisconnected_ShouldPassToNextConnectedPlayer()
	{
		Join("Anna");
		var ben = Join("Ben");

		room.Disconnect("connection-Anna");

		await That(room.Start(ben)).IsTrue().Because("a room must not wait for a host who dropped out of the game");
	}

	[Test]
	public async Task Rejoin_InSecondTab_ShouldKeepFirstTabUpToDate()
	{
		var anna = Join("Anna");

		room.Rejoin(anna, "second-tab");
		room.Disconnect("second-tab");
		room.Rejoin(anna, "third-tab");

		await That(room.Views().Select(entry => entry.ConnectionId)).IsEqualTo(["connection-Anna", "third-tab"]).InAnyOrder()
			.Because("a word found in one tab must also show up in the player's other open tabs");
	}

	[Test]
	public async Task Submit_DuringCountdown_ShouldBeRejected()
	{
		var anna = Join("Anna");
		room.Start(anna);

		var early = room.Submit(anna, Word(0, 1, 2));
		time.TimeProvider.AdvanceBy(Room.Countdown);
		var onTime = room.Submit(anna, Word(0, 1, 2));

		await That(early).IsEqualTo(SubmitResult.NotRunning).Because("the letters are hidden until the countdown ends");
		await That(onTime).IsEqualTo(SubmitResult.Accepted);
	}

	[Test]
	[Arguments("für", "FUER")]
	[Arguments(" Größe ", "GROESSE")]
	[Arguments("Äste", "AESTE")]
	public async Task Normalize_ShouldSpellUmlautsLikeOnTheBoard(string typed, string expected)
	{
		await That(Room.Normalize(typed)).IsEqualTo(expected);
	}

	[Test]
	public async Task Submit_ShouldRejectShortRepeatedAndUntraceableWords()
	{
		var anna = Join("Anna");
		StartRound(anna);
		room.Submit(anna, Word(0, 1, 2));

		await That(room.Submit(anna, Word(0, 1, 2).ToLowerInvariant())).IsEqualTo(SubmitResult.Duplicate);
		await That(room.Submit(anna, "XXXXX")).IsEqualTo(SubmitResult.NotOnBoard).Because("no letter is on a 4×4 board more than three times");
		await That(room.Submit(anna, "AB")).IsEqualTo(SubmitResult.TooShort);
	}

	[Test]
	public async Task Round_ShouldEndAfterTimeAndGrace()
	{
		var anna = Join("Anna");
		room.Start(anna);

		time.TimeProvider.AdvanceBy(Room.Countdown + TimeSpan.FromSeconds(room.Settings.Seconds) + Room.Grace - TimeSpan.FromMilliseconds(1));
		var lateWord = room.Submit(anna, Word(0, 1, 2));
		var phaseBeforeEnd = room.Phase;
		time.TimeProvider.AdvanceBy(TimeSpan.FromMilliseconds(1));

		await That(lateWord).IsEqualTo(SubmitResult.Accepted).Because("a word sent just before the end may arrive a little late");
		await That(phaseBeforeEnd).IsEqualTo(Phase.Playing);
		await That(room.Phase).IsEqualTo(Phase.Review);
		await That(changes).Contains(room).Because("the players must learn that the round ended without doing anything");
	}

	[Test]
	public async Task Round_WithRoundLength_ShouldEndAfterItInsteadOfSettings()
	{
		var quick = new Room("WXYZ", BoardLanguage.De, time, new Random(1), changes.Add, TimeSpan.FromSeconds(15));
		var anna = quick.Join("Anna", "connection-Anna").Player!.Id;
		quick.Start(anna);

		time.TimeProvider.AdvanceBy(Room.Countdown + TimeSpan.FromSeconds(15) + Room.Grace);

		await That(quick.Phase).IsEqualTo(Phase.Review).Because("local tests must not wait for a full round");
	}

	[Test]
	public async Task View_WhilePlaying_ShouldShowOnlyOwnWords()
	{
		var anna = Join("Anna");
		var ben = Join("Ben");
		StartRound(anna);
		room.Submit(anna, Word(0, 1, 2));

		var view = ViewOf(ben);

		await That(view.MyWords).IsEmpty();
		await That(view.Review).IsNull();
		await That(view.Players.Single(player => player.Id == anna).WordCount).IsEqualTo(1)
			.Because("others may see how many words someone has, but not which");
	}

	[Test]
	public async Task Review_WordFoundByTwoPlayers_ShouldCountForNobody()
	{
		var anna = Join("Anna");
		var ben = Join("Ben");
		StartRound(anna);
		var shared = Word(0, 1, 2);
		var own = Word(0, 1, 2, 3);
		room.Submit(anna, shared);
		room.Submit(anna, own);
		room.Submit(ben, shared);
		EndRound();

		var view = ViewOf(anna);

		await That(view.Review!.Single(word => word.Word == shared).Shared).IsTrue();
		await That(view.Players.Single(player => player.Id == anna).RoundPoints).IsEqualTo(Scoring.Points(own));
		await That(view.Players.Single(player => player.Id == ben).RoundPoints).IsEqualTo(0);
	}

	[Test]
	public async Task Review_WordRejectedByMajority_ShouldCountForNobody()
	{
		var anna = Join("Anna");
		var ben = Join("Ben");
		var cleo = Join("Cleo");
		StartRound(anna);
		var doubted = Word(0, 1, 2);
		var kept = Word(0, 1, 2, 3);
		room.Submit(anna, doubted);
		room.Submit(anna, kept);
		EndRound();

		room.Vote(ben, doubted, reject: true);
		room.Vote(cleo, doubted, reject: true);
		room.Vote(ben, kept, reject: true);
		var view = ViewOf(anna);

		await That(view.Review!.Single(word => word.Word == doubted).Rejected).IsTrue();
		await That(view.Review!.Single(word => word.Word == kept).Rejected).IsFalse().Because("one vote out of three is no majority");
		await That(view.Review!.Single(word => word.Word == kept).RejectedBy).IsEqualTo([ben])
			.Because("everyone must see who doubts a word, also before there is a majority");
		await That(view.Players.Single(player => player.Id == anna).RoundPoints).IsEqualTo(Scoring.Points(kept));
	}

	[Test]
	public async Task Review_WithTwoPlayers_ShouldRejectWordWithTheOthersVote()
	{
		var anna = Join("Anna");
		var ben = Join("Ben");
		StartRound(anna);
		var doubted = Word(0, 1, 2);
		room.Submit(anna, doubted);
		EndRound();

		room.Vote(ben, doubted, reject: true);

		await That(ViewOf(anna).Review!.Single().Rejected).IsTrue().Because("the finder doesn't vote, so Ben is the whole majority");
	}

	[Test]
	public async Task Vote_OnOwnWord_ShouldStrikeItAtOnce()
	{
		var anna = Join("Anna");
		Join("Ben");
		Join("Cleo");
		StartRound(anna);
		var own = Word(0, 1, 2);
		room.Submit(anna, own);
		EndRound();

		room.Vote(anna, own, reject: true);

		await That(ViewOf(anna).Review!.Single().Rejected).IsTrue().Because("the finder may take back a word without waiting for the others");
	}

	[Test]
	public async Task Review_OneVoteOfThreeOthers_ShouldNotStrikeWord()
	{
		var anna = Join("Anna");
		var ben = Join("Ben");
		Join("Cleo");
		Join("Dan");
		StartRound(anna);
		var doubted = Word(0, 1, 2);
		room.Submit(anna, doubted);
		EndRound();

		room.Vote(ben, doubted, reject: true);

		await That(ViewOf(anna).Review!.Single().Rejected).IsFalse().Because("one of the three other players is no majority");
	}

	[Test]
	public async Task Vote_WhenTakenBack_ShouldNoLongerCount()
	{
		var anna = Join("Anna");
		var ben = Join("Ben");
		StartRound(anna);
		var doubted = Word(0, 1, 2);
		room.Submit(anna, doubted);
		EndRound();

		room.Vote(ben, doubted, reject: true);
		room.Vote(ben, doubted, reject: false);

		await That(ViewOf(anna).Review!.Single().RejectedBy).IsEmpty();
	}

	[Test]
	public async Task OpenLobby_ShouldAddRoundPointsToTotals()
	{
		var anna = Join("Anna");
		StartRound(anna);
		var word = Word(0, 1, 2, 3);
		room.Submit(anna, word);
		EndRound();

		room.OpenLobby(anna);
		var view = ViewOf(anna);

		await That(room.Phase).IsEqualTo(Phase.Lobby);
		await That(view.Players.Single().Total).IsEqualTo(Scoring.Points(word));
		await That(view.MyWords).IsEmpty();
	}

	[Test]
	public async Task Ready_FromEveryone_ShouldStartNextRoundAndKeepPoints()
	{
		var anna = Join("Anna");
		var ben = Join("Ben");
		StartRound(anna);
		var word = Word(0, 1, 2, 3);
		room.Submit(anna, word);
		EndRound();

		room.Ready(anna, isReady: true);
		var phaseWithOneReady = room.Phase;
		room.Ready(ben, isReady: true);

		await That(phaseWithOneReady).IsEqualTo(Phase.Review).Because("the round only continues when everyone agreed");
		await That(room.Phase).IsEqualTo(Phase.Playing);
		await That(room.Round).IsEqualTo(2);
		await That(ViewOf(anna).Players.Single(player => player.Id == anna).Total).IsEqualTo(Scoring.Points(word));
	}

	[Test]
	public async Task Ready_WhenTakenBack_ShouldKeepWaiting()
	{
		var anna = Join("Anna");
		var ben = Join("Ben");
		StartRound(anna);
		EndRound();

		room.Ready(anna, isReady: true);
		room.Ready(anna, isReady: false);
		room.Ready(ben, isReady: true);

		await That(room.Phase).IsEqualTo(Phase.Review);
	}

	[Test]
	public async Task Ready_ShouldNotWaitForDisconnectedPlayers()
	{
		var anna = Join("Anna");
		var ben = Join("Ben");
		Join("Cleo");
		StartRound(anna);
		EndRound();

		room.Ready(anna, isReady: true);
		room.Ready(ben, isReady: true);
		var phaseBeforeCleoDropped = room.Phase;
		room.Disconnect("connection-Cleo");

		await That(phaseBeforeCleoDropped).IsEqualTo(Phase.Review);
		await That(room.Phase).IsEqualTo(Phase.Playing).Because("a dropped connection must not block the others");
	}

	private string Join(string name) => room.Join(name, "connection-" + name).Player!.Id;

	private string Word(params int[] tiles) => string.Concat(tiles.Select(tile => room.Board!.Tiles[tile]));

	private RoomView ViewOf(string playerId) => room.Views().Single(entry => entry.View.MyId == playerId).View;

	private void StartRound(string host)
	{
		room.Start(host);
		time.TimeProvider.AdvanceBy(Room.Countdown);
	}

	private void EndRound() => time.TimeProvider.AdvanceBy(TimeSpan.FromSeconds(room.Settings.Seconds) + Room.Grace);
}
