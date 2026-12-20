using Stello.Engine;

namespace Stello.Ggs.Tests;

/// <summary>Parses the sessions captured on skatgame.net.</summary>
public class ParserTests
{
    [Fact]
    public void Continuation_lines_join_their_message_across_chunks()
    {
        var framer = new GgsFramer();
        var messages = new List<GgsMessage>();
        messages.AddRange(framer.Push("READY\r\n/os: update .26 8 K?\r\n|  1: "));
        messages.AddRange(framer.Push("E6\r\n|line two\r"));
        messages.AddRange(framer.Push("\nREADY\r\n"));
        messages.AddRange(framer.Flush());

        Assert.Equal(["READY", "/os: update .26 8 K?", "READY"], messages.Select(m => m.Header));
        Assert.Equal(["  1: E6", "line two"], messages[1].Lines);
    }

    [Fact]
    public void Messages_print_as_received()
    {
        Assert.Equal("READY", new GgsMessage("READY", []).ToString());
        Assert.Equal("/os: update .1 8 K?\n|  1: E6\n|", new GgsMessage("/os: update .1 8 K?", ["  1: E6", ""]).ToString());
    }

    [Fact]
    public void A_prompt_without_newline_completes_on_flush()
    {
        var framer = new GgsFramer();
        // The empty line completes the banner line; the prompt has no newline and waits for the quiet moment.
        Assert.Equal(["(C) Michael Buro"], framer.Push("(C) Michael Buro\r\n\r\n: Enter login (yours, or one you'd like to use).").Select(m => m.Header));
        Assert.True(framer.HasPending);
        Assert.Equal(GgsPrompt.Login, GgsParser.Parse(framer.Flush().Single()));
    }

    [Fact]
    public void Every_os_message_of_the_captures_parses()
    {
        foreach (string file in new[] { "capture-timeout.txt", "capture-8-8k.txt", "capture-synchro-asker.txt", "capture-synchro-acceptor.txt" })
        {
            foreach (GgsMessage message in Capture.Load(file).Messages().Where(m => m.IsFromOthelloService))
            {
                object? parsed = GgsParser.Parse(message);
                bool expectedUnknown = message.Header.StartsWith("/os: finger", StringComparison.Ordinal)
                    || message.Header.StartsWith("/os: history", StringComparison.Ordinal)
                    || message.Header.StartsWith("/os: different players", StringComparison.Ordinal);
                Assert.True(parsed is not null || expectedUnknown, $"{file}: {message.Header}");
            }
        }
    }

    [Fact]
    public void A_join_at_the_start_parses()
    {
        GgsBoardMessage join = Boards("capture-8-8k.txt").First();

        Assert.True(join.IsJoin);
        Assert.Equal(".26", join.GameId);
        Assert.Equal(GgsMatchType.Parse("8"), join.Type);
        Assert.Null(join.Komi);
        Assert.Equal(Board.Initial, join.Board);
        Assert.Equal(Player.Black, join.ToMove);
        Assert.Equal(Board.Initial, join.StartBoard);
        Assert.Equal(0, join.MoveNumber);
        Assert.Empty(join.Moves);
        Assert.Equal(2, join.Sides.Count);
        Assert.Equal(new GgsPlayer("stlcap1", 1720.0), join.Sides[0].Player);
        Assert.Equal(Player.Black, join.Sides[0].Color);
        Assert.Equal(Player.White, join.Sides[1].Color);
        Assert.Equal(TimeSpan.FromSeconds(119), join.Sides[0].Clock.Main);
        Assert.Equal(TimeSpan.FromSeconds(120), join.Sides[1].Clock.Main);
    }

    [Fact]
    public void An_update_carries_the_last_move_and_position()
    {
        GgsBoardMessage update = Boards("capture-8-8k.txt").Skip(1).First();

        Assert.False(update.IsJoin);
        Assert.Equal(1, update.MoveNumber);
        Assert.Equal("e6", update.Moves.Single().Move.ToString());
        Assert.Equal(Board.Initial.Play(Player.Black, Square.At(4, 5)), update.Board);
        Assert.Equal(Player.White, update.ToMove);
    }

    [Fact]
    public void Every_update_of_a_game_replays_on_the_board()
    {
        List<GgsBoardMessage> boards = Boards("capture-8-8k.txt").Where(b => b.GameId == ".26").ToList();
        Board board = boards[0].Board;
        Player toMove = boards[0].ToMove;
        foreach (GgsBoardMessage update in boards.Skip(1))
        {
            Move move = update.Moves.Single().Move;
            if (move.Square is { } square)
            {
                board = board.Play(toMove, square);
            }

            // A pass (sent by the player, GGS never passes for them) is a move like any other.
            toMove = toMove.Opponent();

            Assert.Equal(update.Board, board);
            Assert.Equal(update.ToMove, toMove);
        }

        Assert.True(board.IsGameOver);
    }

    [Fact]
    public void A_komi_game_joins_without_colours_then_again_with_komi_and_moves()
    {
        List<GgsBoardMessage> boards = Boards("capture-8-8k.txt").Where(b => b.GameId == ".17").ToList();

        GgsBoardMessage first = boards[0];
        Assert.True(first.Type.Komi);
        Assert.Null(first.Komi);
        Assert.All(first.Sides, side => Assert.Null(side.Color));

        GgsBoardMessage second = boards[1];
        Assert.True(second.IsJoin);
        Assert.Equal(-2.0, second.Komi);
        Assert.Equal(1, second.MoveNumber);
        Assert.Equal(Board.Initial, second.StartBoard);
        Assert.Equal("d3", second.Moves.Single().Move.ToString());
        Assert.Equal(-2.0, second.Moves.Single().Eval);
        Assert.Equal(Player.White, second.ToMove);
        Assert.NotNull(second.StartSides);
        Assert.Equal(GgsClock.Parse("02:00//02:00"), second.StartSides![0].Clock);
    }

    [Fact]
    public void Synchro_games_have_two_ids_with_swapped_colours()
    {
        List<GgsBoardMessage> joins = Boards("capture-synchro-acceptor.txt").Where(b => b.IsJoin).Take(2).ToList();

        Assert.Equal([".31.0", ".31.1"], joins.Select(j => j.GameId));
        Assert.All(joins, j => Assert.Equal(".31", j.MatchId));
        Assert.Equal(Player.Black, joins[0].SideOf("stlcap2")!.Color);
        Assert.Equal(Player.White, joins[1].SideOf("stlcap2")!.Color);
    }

    [Fact]
    public void Random_games_start_from_the_drawn_position()
    {
        GgsBoardMessage join = Boards("capture-synchro-asker.txt").First(b => b.GameId == ".9.0");
        Assert.Equal(GgsMatchType.Parse("s8r16"), join.Type);
        Assert.Equal(16, join.Board.Count(Player.Black) + join.Board.Count(Player.White));
        Assert.Equal(join.Board, join.StartBoard);
    }

    [Fact]
    public void Requests_matches_ends_and_timeouts_parse()
    {
        List<object?> parsed = Capture.Load("capture-synchro-acceptor.txt").Messages().Select(GgsParser.Parse).ToList();

        GgsRequestMessage request = parsed.OfType<GgsRequestMessage>().First();
        Assert.True(request.Added);
        Assert.Equal(".32", request.Id);
        Assert.Equal(new GgsPlayer("stlcap1", 1720.0), request.Challenger);
        Assert.Equal(new GgsPlayer("stlcap2", 1720.0), request.Opponent);
        Assert.Equal(GgsMatchType.Parse("s8"), request.Type);
        Assert.Equal('U', request.Kind);
        Assert.Equal(TimeSpan.FromMinutes(2), request.ChallengerClock.Main);
        Assert.Equal(request.ChallengerClock, request.OpponentClock);

        GgsMatchMessage start = parsed.OfType<GgsMatchMessage>().First();
        Assert.True(start.Started);
        Assert.Equal(".31", start.Id);
        Assert.False(start.Rated);

        GgsMatchMessage end = parsed.OfType<GgsMatchMessage>().First(m => !m.Started);
        Assert.Equal(-1.0, end.Result);

        GgsGameEndMessage gameEnd = parsed.OfType<GgsGameEndMessage>().First(e => e.GameId == ".31.0");
        Assert.Equal(new GgsGameEndMessage(".31.0", "stlcap1", "stlcap2", 0), gameEnd);

        var timeouts = Capture.Load("capture-timeout.txt").Messages().Select(GgsParser.Parse).OfType<GgsTimeoutMessage>().ToList();
        Assert.Equal([new GgsTimeoutMessage(".21", "stlcap1", false), new GgsTimeoutMessage(".21", "stlcap1", true)], timeouts);
    }

    [Fact]
    public void Global_requests_and_stored_requests_parse()
    {
        var global = (GgsRequestMessage)GgsParser.Parse(new GgsMessage("/os: +  .40 1720.0 stlcap1  05:00//02:00        8 R *      *", []))!;
        Assert.Null(global.Opponent);
        Assert.True(global.Rated);

        var unequal = (GgsRequestMessage)GgsParser.Parse(new GgsMessage("/os: +  .41 2100.5 ant      01:00//00:30       8k U 1720.0 stello   05:00//02:00", []))!;
        Assert.Equal(TimeSpan.FromMinutes(1), unequal.ChallengerClock.Main);
        Assert.Equal(TimeSpan.FromMinutes(5), unequal.OpponentClock.Main);

        var withdrawn = (GgsRequestMessage)GgsParser.Parse(new GgsMessage("/os: -  .41 2100.5 ant      01:00//00:30       8k U 1720.0 stello   05:00//02:00", []))!;
        Assert.False(withdrawn.Added);
    }

    private static IEnumerable<GgsBoardMessage> Boards(string file) =>
        Capture.Load(file).Messages().Select(GgsParser.Parse).OfType<GgsBoardMessage>();
}
