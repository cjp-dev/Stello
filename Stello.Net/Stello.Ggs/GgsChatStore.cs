using System.Text.Json;
using System.Text.Json.Serialization;

namespace Stello.Ggs;

/// <summary>
/// One login's conversations, kept in a file between sessions (or only in memory without one): a line of JSON for each
/// message, for each time a conversation was read, and for each message that did not arrive. Thread-safe.
/// </summary>
public sealed class GgsChatStore
{
    /// <summary>The newest messages kept of each conversation.</summary>
    public const int MaxLines = 1000;

    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly Lock _lock = new();
    private readonly Dictionary<string, Talk> _talks = [];
    private readonly string? _path;
    private bool _failed;

    /// <param name="path">The file to add to; null keeps the conversations in memory only.</param>
    public GgsChatStore(string? path = null) => _path = path;

    /// <summary>The conversations could not be saved (raised on the thread that saved them; once until it works again).</summary>
    public event Action<string>? SaveFailed;

    /// <summary>Changes with every message and every mark.</summary>
    public int Version { get; private set; }

    /// <summary>Everyone Stello has talked with, and channels: the latest message first.</summary>
    public IReadOnlyList<string> Conversations => [.. Latest.Select(t => t.Conversation)];

    /// <summary>The conversations with the time of their latest message, the latest first.</summary>
    public IReadOnlyList<(string Conversation, DateTime Time)> Latest
    {
        get
        {
            lock (_lock)
            {
                return [.. _talks.Where(t => t.Value.Lines.Count > 0).Select(t => (t.Key, t.Value.Lines[^1].Time)).OrderByDescending(t => t.Time)];
            }
        }
    }

    /// <summary>The file of a login; characters that Windows doesn't allow in a file name become <c>_</c>.</summary>
    public static string FileName(string login) => $"chat-{GgsArchive.Sanitize(login)}.jsonl";

    /// <summary>
    /// Reads the saved conversations; damaged lines are skipped. A file that can't be opened is left alone, and nothing is
    /// added to it. <paramref name="problem"/> says so.
    /// </summary>
    public static GgsChatStore Load(string path, out string? problem)
    {
        problem = null;
        try
        {
            var store = new GgsChatStore(path);
            if (File.Exists(path))
            {
                string text = File.ReadAllText(path);
                int lines = 0;
                foreach (string line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    lines++;
                    store.Replay(line);
                }

                store.Tidy(lines, endsInLine: text.Length == 0 || text.EndsWith('\n'));
            }

            return store;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            problem = $"The conversations in {path} could not be read: {ex.Message} New messages are not saved.";
            return new GgsChatStore();
        }
    }

    /// <summary>The messages of a conversation, oldest first.</summary>
    public IReadOnlyList<GgsChatLine> Lines(string conversation)
    {
        lock (_lock)
        {
            return _talks.TryGetValue(conversation, out Talk? talk) ? [.. talk.Lines] : [];
        }
    }

    /// <summary>Received messages since the conversation was last read.</summary>
    public int Unread(string conversation)
    {
        lock (_lock)
        {
            return _talks.TryGetValue(conversation, out Talk? talk) ? talk.Unread : 0;
        }
    }

    /// <summary>The user has seen everything in the conversation.</summary>
    public void MarkRead(string conversation, DateTime now)
    {
        lock (_lock)
        {
            if (!_talks.TryGetValue(conversation, out Talk? talk) || talk.Unread == 0)
            {
                return;
            }

            talk.Unread = 0;
            Version++;
        }

        Append(new Entry { Time = now, Conversation = conversation, Read = true });
    }

    internal void Add(GgsChatLine line)
    {
        lock (_lock)
        {
            Apply(line);
        }

        Append(ToEntry(line));
    }

    /// <summary>GGS refused the last message to this player or channel. The latest one not yet marked is it.</summary>
    internal void MarkUndelivered(string conversation, DateTime now)
    {
        lock (_lock)
        {
            if (!ApplyUndelivered(conversation))
            {
                return;
            }
        }

        Append(new Entry { Time = now, Conversation = conversation, Undelivered = true });
    }

    private void Apply(GgsChatLine line)
    {
        if (!_talks.TryGetValue(line.Conversation, out Talk? talk))
        {
            _talks[line.Conversation] = talk = new Talk();
        }

        talk.Lines.Add(line);
        if (talk.Lines.Count > MaxLines)
        {
            talk.Lines.RemoveAt(0);
        }

        if (!line.Sent)
        {
            talk.Unread++;
        }

        Version++;
    }

    private bool ApplyUndelivered(string conversation)
    {
        int index = _talks.TryGetValue(conversation, out Talk? talk) ? talk.Lines.FindLastIndex(l => l is { Sent: true, Undelivered: false }) : -1;
        if (index < 0)
        {
            return false;
        }

        talk!.Lines[index] = talk.Lines[index] with { Undelivered = true };
        Version++;
        return true;
    }

    private void Replay(string line)
    {
        Entry? entry;
        try
        {
            entry = JsonSerializer.Deserialize<Entry>(line, Json);
        }
        catch (JsonException)
        {
            return;
        }

        if (entry?.Conversation is not { Length: > 0 } conversation)
        {
            return;
        }

        if (entry is { From: { } from, Text: { } text })
        {
            Apply(new GgsChatLine(entry.Time, conversation, from, text) { Sent = entry.Sent, Automatic = entry.Automatic, Undelivered = entry.Undelivered });
        }
        else if (entry.Undelivered)
        {
            ApplyUndelivered(conversation);
        }
        else if (entry.Read && _talks.TryGetValue(conversation, out Talk? talk))
        {
            talk.Unread = 0;
        }
    }

    /// <summary>Writes the file again when most of it is no longer used, and ends a line that was cut off.</summary>
    private void Tidy(int lines, bool endsInLine)
    {
        int kept = _talks.Values.Sum(t => t.Lines.Count);
        if (lines <= (2 * kept) + 100)
        {
            if (!endsInLine)
            {
                File.AppendAllText(_path!, "\n");
            }

            return;
        }

        // The read marks go where they were, so that the same messages are unread the next time.
        IEnumerable<Entry> entries = _talks.SelectMany(t =>
        {
            int received = t.Value.Lines.Count(l => !l.Sent) - t.Value.Unread;
            var result = new List<Entry>();
            foreach (GgsChatLine line in t.Value.Lines)
            {
                result.Add(ToEntry(line));
                if (!line.Sent && --received == 0)
                {
                    result.Add(new Entry { Time = line.Time, Conversation = t.Key, Read = true });
                }
            }

            return result;
        });
        string temporary = _path + ".tmp";
        File.WriteAllLines(temporary, entries.Select(e => JsonSerializer.Serialize(e, Json)));
        File.Move(temporary, _path!, overwrite: true);
    }

    private void Append(Entry entry)
    {
        if (_path is null)
        {
            return;
        }

        string? error = null;
        lock (_lock)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
                File.AppendAllText(_path, JsonSerializer.Serialize(entry, Json) + "\n");
                _failed = false;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                error = _failed ? null : ex.Message;
                _failed = true;
            }
        }

        if (error is not null)
        {
            SaveFailed?.Invoke($"Could not save the conversation: {error}");
        }
    }

    private static Entry ToEntry(GgsChatLine line) => new()
    {
        Time = line.Time,
        Conversation = line.Conversation,
        From = line.From,
        Text = line.Text,
        Sent = line.Sent,
        Automatic = line.Automatic,
        Undelivered = line.Undelivered,
    };

    private sealed class Talk
    {
        public List<GgsChatLine> Lines { get; } = [];

        public int Unread { get; set; }
    }

    /// <summary>A line of the file: a message (From and Text), or a mark for its conversation.</summary>
    private sealed record Entry
    {
        public DateTime Time { get; init; }

        public string? Conversation { get; init; }

        public string? From { get; init; }

        public string? Text { get; init; }

        public bool Sent { get; init; }

        public bool Automatic { get; init; }

        public bool Undelivered { get; init; }

        public bool Read { get; init; }
    }
}
