using System.Globalization;

namespace Stello.Engine;

/// <summary>Cached result for the best remaining unbooked move of a canonical book position (Phase 7 Item 3A).</summary>
internal readonly record struct BookDeviationEntry(
    ulong RemainingMask,
    Square BestMove,
    short Value,
    BookOrigin Origin,
    BookEffort Effort);

/// <summary>
/// Thread-safe tool-side persistent cache of completed <c>onlyMoves</c> deviation searches keyed by
/// <see cref="BookKey"/>, invalidated whenever the unbooked move mask, search effort, or engine version changes.
/// Interrupted searches are never stored.
/// </summary>
internal sealed class BookDeviationCache
{
    private readonly object _gate = new();
    private readonly Dictionary<(BookKey Key, ulong RemainingMask), BookDeviationEntry> _entries = [];
    private int _hits;
    private int _misses;

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _entries.Count;
            }
        }
    }

    public int Hits => Volatile.Read(ref _hits);

    public int Misses => Volatile.Read(ref _misses);

    public static ulong TransformMask(ulong mask, OpeningBook.Symmetry symmetry)
    {
        if (symmetry == OpeningBook.Symmetry.Identity)
        {
            return mask;
        }

        ulong result = 0;
        foreach (Square sq in Square.InMask(mask))
        {
            result |= OpeningBook.Transform(sq, symmetry).Bit;
        }

        return result;
    }

    public bool TryGet(
        BookKey key,
        ulong canonicalRemainingMask,
        SearchLimits limits,
        int childEmptyCount,
        out BookDeviationEntry entry)
    {
        lock (_gate)
        {
            if (_entries.TryGetValue((key, canonicalRemainingMask), out BookDeviationEntry stored)
                && IsSatisfied(stored, limits, childEmptyCount))
            {
                Interlocked.Increment(ref _hits);
                entry = stored;
                return true;
            }
        }

        Interlocked.Increment(ref _misses);
        entry = default;
        return false;
    }

    public void Set(BookKey key, BookDeviationEntry entry)
    {
        lock (_gate)
        {
            _entries[(key, entry.RemainingMask)] = entry;
        }
    }

    /// <summary>
    /// Searches <paramref name="remaining"/> (or returns a matching entry from <paramref name="cache"/>), caching
    /// completed searches cleanly and leaving interrupted searches uncached.
    /// </summary>
    public static (short Value, BookOrigin Origin, BookEffort Effort, Square Move) SearchOrGet(
        SearchEngine engine,
        Board board,
        Player player,
        BookKey key,
        OpeningBook.Symmetry symmetry,
        ulong remaining,
        SearchLimits limits,
        BookDeviationCache? cache,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        ulong canonicalMask = TransformMask(remaining, symmetry);
        if (cache is not null && cache.TryGet(key, canonicalMask, limits, board.EmptyCount - 1, out BookDeviationEntry cached))
        {
            return (cached.Value, cached.Origin, cached.Effort, OpeningBook.Transform(cached.BestMove, symmetry));
        }

        engine.ClearHash();
        (int value, BookOrigin origin, BookEffort effort, Square square) =
            BookSearch.Search(engine, board, player, remaining, limits, cancellationToken);
        short clamped = BookMinimax.Clamp(value);

        cache?.Set(key, new BookDeviationEntry(
            canonicalMask,
            OpeningBook.Transform(square, symmetry),
            clamped,
            origin,
            effort));

        return (clamped, origin, effort, square);
    }

    public static BookDeviationCache Load(string path)
    {
        if (!File.Exists(path))
        {
            return new BookDeviationCache();
        }

        using StreamReader reader = File.OpenText(path);
        return Read(reader);
    }

    public static BookDeviationCache Read(TextReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);

        var cache = new BookDeviationCache();
        while (reader.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#'))
            {
                continue;
            }

            string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 6)
            {
                continue;
            }

            string[] keyParts = parts[0].Split(':');
            string[] effortParts = parts[5].Split(':');
            if (keyParts.Length != 3 || effortParts.Length != 3)
            {
                continue;
            }

            if (!ulong.TryParse(keyParts[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong black)
                || !ulong.TryParse(keyParts[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong white)
                || !Enum.TryParse(keyParts[2], out Player toMove)
                || !ulong.TryParse(parts[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong mask)
                || !Square.TryParse(parts[2], out Square? square)
                || !short.TryParse(parts[3], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out short value)
                || !BookTextFormat.TryParseOrigin(parts[4], out BookOrigin origin)
                || !BookTextFormat.TryParseEffort(effortParts[0], effortParts[1], effortParts[2], out BookEffort effort))
            {
                continue;
            }

            cache.Set(new BookKey(black, white, toMove), new BookDeviationEntry(mask, square.Value, value, origin, effort));
        }

        return cache;
    }

    public void Write(TextWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);

        KeyValuePair<(BookKey Key, ulong RemainingMask), BookDeviationEntry>[] snapshot;
        lock (_gate)
        {
            snapshot = _entries
                .OrderBy(p => p.Key.Key.Black)
                .ThenBy(p => p.Key.Key.White)
                .ThenBy(p => p.Key.Key.ToMove)
                .ThenBy(p => p.Key.RemainingMask)
                .ToArray();
        }

        writer.WriteLine("# Stello deviation cache v1");
        foreach (((BookKey key, _), BookDeviationEntry entry) in snapshot)
        {
            writer.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"{key.Black:x16}:{key.White:x16}:{key.ToMove} {entry.RemainingMask:x16} {entry.BestMove} {entry.Value} {BookTextFormat.OriginChar(entry.Origin)} {BookTextFormat.LimitText(entry.Effort)}:d{entry.Effort.DepthReached}:v{entry.Effort.EngineVersion}"));
        }
    }

    private static bool IsSatisfied(BookDeviationEntry entry, SearchLimits limits, int childEmptyCount)
    {
        if (BookTrimmer.IsUnsupportedProof(entry.Origin, entry.Effort, childEmptyCount))
        {
            return false;
        }

        if (entry.Origin == BookOrigin.Exact
            && (entry.Effort.Kind != EffortKind.Time || entry.Effort.EngineVersion >= 5))
        {
            return true;
        }

        BookEffort target = BookEffort.For(limits, 0);
        return entry.Effort.EngineVersion == OpeningBook.EngineVersion
            && entry.Effort.Kind == target.Kind
            && entry.Effort.Amount >= target.Amount;
    }
}
