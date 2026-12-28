using System.Text;

namespace Stello.Ggs;

/// <summary>
/// Splits the text from GGS into messages. A message is a line followed by its continuation lines, which start with
/// <c>|</c> (the server's <c>\</c> line separator inside a tell). A message is complete when the next line that does not
/// start with <c>|</c> arrives, or when the connection has been quiet for a moment (<see cref="Flush"/>).
/// Central's login prompts end without a newline, so <see cref="Flush"/> also completes a pending prompt line.
/// </summary>
public sealed class GgsFramer
{
    private readonly StringBuilder _partial = new();
    private string? _header;
    private readonly List<string> _lines = [];
    private bool _afterEmptyLine;
    private bool _headerAfterEmptyLine;

    /// <summary>True when a message or part of a line is waiting for <see cref="Flush"/>.</summary>
    public bool HasPending => _header is not null || _partial.Length > 0;

    /// <summary>Adds received text and returns the messages it completed.</summary>
    public List<GgsMessage> Push(ReadOnlySpan<char> text)
    {
        var done = new List<GgsMessage>();
        foreach (char c in text)
        {
            if (c == '\n')
            {
                AddLine(_partial.ToString(), done);
                _partial.Clear();
            }
            else if (c != '\r')
            {
                _partial.Append(c);
            }
        }

        return done;
    }

    /// <summary>Completes the pending message (and a prompt without a newline) after a quiet moment.</summary>
    public List<GgsMessage> Flush()
    {
        var done = new List<GgsMessage>();
        if (_partial.Length > 0 && _partial.ToString().StartsWith(": ", StringComparison.Ordinal))
        {
            AddLine(_partial.ToString(), done);
            _partial.Clear();
        }

        Complete(done);
        return done;
    }

    private void AddLine(string line, List<GgsMessage> done)
    {
        if (line.StartsWith('|') && _header is not null)
        {
            _lines.Add(line[1..]);
            return;
        }

        Complete(done);
        if (line.Trim().Length == 0)
        {
            _afterEmptyLine = true;
            return;
        }

        _header = line.TrimEnd();
        _headerAfterEmptyLine = _afterEmptyLine;
        _afterEmptyLine = false;
    }

    private void Complete(List<GgsMessage> done)
    {
        if (_header is not null)
        {
            done.Add(new GgsMessage(_header, [.. _lines]) { AfterEmptyLine = _headerAfterEmptyLine });
            _header = null;
            _lines.Clear();
        }
    }
}
