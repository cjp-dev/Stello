using System.Text.Json;
using Stello.Engine;

namespace Stello.FlipSight;

/// <summary>What an event did to the state.</summary>
/// <param name="Changed">Something to look at.</param>
/// <param name="Problem">The event can't be followed from what is known: the whole state must be fetched again.</param>
public readonly record struct FlipSightChange(bool Changed, string? Problem = null);

/// <summary>
/// The bot and its matches, as the site's events tell them. A new connection starts with the whole state; after that a
/// match comes whole when it starts or when one of its games ends, and otherwise only the new moves do. Those are played on
/// the known board by the rules. If one is missing or doesn't fit, nothing is guessed. The same rules as
/// <c>apply_move_event</c> in the site's own connector. Not thread-safe.
/// </summary>
public sealed class FlipSightState
{
    private readonly Dictionary<long, FlipSightMatch> _matches = [];

    /// <summary>Stello's bot; null before the first state.</summary>
    public FlipSightBotInfo? Bot { get; set; }

    public IReadOnlyCollection<FlipSightMatch> Matches => _matches.Values;

    public FlipSightMatch? Match(long id) => _matches.GetValueOrDefault(id);

    public void Remove(long id) => _matches.Remove(id);

    /// <summary>Takes an event of the types <c>state</c>, <c>match</c> and <c>move</c>; others change nothing.</summary>
    public FlipSightChange Apply(JsonElement message)
    {
        switch (message.Text("type"))
        {
            case "state" when message.Bool("ok") != false:
                Replace(message);
                return new FlipSightChange(true);
            case "match" when message.Get("match") is { } match:
                return new FlipSightChange(Merge(FlipSightMatch.From(match)));
            case "move":
                return Play(message);
            default:
                return default;
        }
    }

    /// <summary>Adds the evaluations of another view of a match to the moves that lack one; the rest of it is not taken.</summary>
    public bool AddEvals(FlipSightMatch other)
    {
        if (!_matches.TryGetValue(other.Id, out FlipSightMatch? match) || match.Legs.Count != other.Legs.Count)
        {
            return false;
        }

        bool changed = false;
        FlipSightLeg[] legs = [.. match.Legs.Zip(other.Legs, (mine, theirs) =>
        {
            FlipSightMove[] history = [.. mine.History];
            bool added = false;
            for (int i = 0; i < Math.Min(history.Length, theirs.History.Count); i++)
            {
                if (history[i].Eval is null && theirs.History[i].Eval is double eval && history[i].Move == theirs.History[i].Move)
                {
                    history[i] = history[i] with { Eval = eval };
                    added = true;
                }
            }

            changed |= added;
            return added ? mine with { History = history } : mine;
        })];
        if (changed)
        {
            _matches[other.Id] = match with { Legs = legs };
        }

        return changed;
    }

    private void Replace(JsonElement state)
    {
        Bot = state.Get("bot") is { } bot ? FlipSightBotInfo.From(bot) ?? Bot : Bot;
        FlipSightMatch[] old = [.. _matches.Values];
        _matches.Clear();
        foreach (FlipSightMatch match in state.Items("matches").Select(FlipSightMatch.From).OfType<FlipSightMatch>())
        {
            // An event may have overtaken the state.
            FlipSightMatch? known = Array.Find(old, m => m.Id == match.Id);
            _matches[match.Id] = known is not null && IsOlder(match, known) ? known : KeepEvals(match, known);
        }
    }

    private bool Merge(FlipSightMatch? match)
    {
        if (match is null)
        {
            return false;
        }

        FlipSightMatch? known = _matches.GetValueOrDefault(match.Id);
        if (known is not null)
        {
            if (IsOlder(match, known))
            {
                return false;
            }

            if (match.Legs.Count == 0 && known.Legs.Count > 0 && SameGame(match, known))
            {
                match = match with { Legs = known.Legs, Opening = known.Opening, Revision = known.Revision };
            }
        }

        _matches[match.Id] = KeepEvals(match, known);
        return true;
    }

    // Evaluations read from the public view are not in every whole match.
    private static FlipSightMatch KeepEvals(FlipSightMatch match, FlipSightMatch? known)
    {
        if (known is null || !SameGame(match, known) || match.Legs.Count != known.Legs.Count)
        {
            return match;
        }

        return match with
        {
            Legs = [.. match.Legs.Zip(known.Legs, (now, before) => now with
            {
                History = [.. now.History.Select((m, i) => m.Eval is null && i < before.History.Count && before.History[i].Move == m.Move
                    ? m with { Eval = before.History[i].Eval } : m)],
            })],
        };
    }

    private static bool SameGame(FlipSightMatch a, FlipSightMatch b) => a.RoomCreatedAt == b.RoomCreatedAt && a.RoundNumber == b.RoundNumber;

    private static bool IsOlder(FlipSightMatch match, FlipSightMatch known)
    {
        if (!SameGame(match, known))
        {
            // A person's room starts a new round with the same number.
            int room = string.CompareOrdinal(match.RoomCreatedAt, known.RoomCreatedAt);
            return room < 0 || (room == 0 && match.RoundNumber < known.RoundNumber);
        }

        if (known.IsOver && !match.IsOver)
        {
            return true;
        }

        // The match's own number doesn't move on with move events, but those of its games do.
        return (match.Revision >= 0 && match.Revision < known.Revision)
            || (match.Legs.Count == known.Legs.Count && match.Legs.Zip(known.Legs).Any(l => l.First.Revision < l.Second.Revision));
    }

    private FlipSightChange Play(JsonElement message)
    {
        if (message.Integer("match_id") is not long id || message.Integer("leg") is not long number || message.Integer("index") is not (long index and >= 0)
            || FlipSightLeg.PlayerOf(message.Integer("turn")) is not { } turn || message.Integer("revision") is not long revision
            || FlipSightLeg.ClocksOf(message.Items("clocks_ms")) is not { } clocks || message.Integer("turn_started_ms") is not long started
            || message.Items("moves") is not { Count: > 0 } texts)
        {
            return new FlipSightChange(false, "a move event without the expected fields");
        }

        string where = $"match {id} game {number + 1}";
        var moves = new List<Move>();
        foreach (JsonElement text in texts)
        {
            if (text.ValueKind != JsonValueKind.String || !TryParseMove(text.GetString()!, out Move move))
            {
                return new FlipSightChange(false, $"{where}: an unreadable move");
            }

            moves.Add(move);
        }

        if (!_matches.TryGetValue(id, out FlipSightMatch? match))
        {
            return new FlipSightChange(false, $"{where}: a move in an unknown match");
        }

        if (!match.IsRunning || number < 0 || number >= match.Legs.Count || match.Legs[(int)number] is not { IsActive: true } leg)
        {
            return new FlipSightChange(false, $"{where}: a move in a game that isn't running");
        }

        int known = leg.History.Count;
        if (index > known)
        {
            return new FlipSightChange(false, $"{where}: moves are missing (from number {index}, {known} known)");
        }

        int overlap = known - (int)index;
        for (int i = 0; i < Math.Min(overlap, moves.Count); i++)
        {
            if (leg.History[(int)index + i].Move != moves[i])
            {
                return new FlipSightChange(false, $"{where}: move {index + i} differs from the known one");
            }
        }

        if (overlap >= moves.Count)
        {
            // All known already: a repeated line.
            return default;
        }

        if (revision < leg.Revision)
        {
            return new FlipSightChange(false, $"{where}: position {revision} is older than the known {leg.Revision}");
        }

        Board board = leg.Board;
        Player mover = leg.Turn;
        List<FlipSightMove> history = [.. leg.History];
        foreach (Move move in moves.Skip(overlap))
        {
            if (move.Square is { } square ? !board.IsLegal(mover, square) : board.HasLegalMove(mover))
            {
                return new FlipSightChange(false, $"{where}: {move} is not legal on the known board");
            }

            board = move.Square is { } played ? board.Play(mover, played) : board;
            history.Add(new FlipSightMove(mover, move, null));
            mover = mover.Opponent();
        }

        if (mover != turn)
        {
            return new FlipSightChange(false, $"{where}: the side to move doesn't follow from the moves");
        }

        FlipSightLeg[] legs = [.. match.Legs];
        legs[number] = leg with { Board = board, Turn = turn, Revision = revision, Clocks = clocks, TurnStartedMs = started, History = history };
        _matches[id] = match with { Legs = legs };
        return new FlipSightChange(true);
    }

    private static bool TryParseMove(string text, out Move move)
    {
        move = Move.Pass;
        if (text.Equals("pass", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!Square.TryParse(text.ToLowerInvariant(), out Square? square))
        {
            return false;
        }

        move = new Move(square.Value);
        return true;
    }
}
