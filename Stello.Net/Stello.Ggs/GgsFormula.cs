using System.Globalization;
using System.Text.RegularExpressions;

namespace Stello.Ggs;

/// <summary>A match request as the server's formulas see it: <c>ask &lt;type&gt; [clock [clock]] &lt;opponent&gt;</c>.</summary>
/// <param name="AskerClock">The asking player's clock, or null when it was not given or not in full (server defaults).</param>
/// <param name="OpponentClock">The asked player's clock (the asker's unless given).</param>
public sealed partial record GgsAsk(GgsMatchType Type, GgsClock? AskerClock, GgsClock? OpponentClock, string Opponent)
{
    /// <summary>Asked as a rated game (the asker's <c>rated</c> setting when the server read the request).</summary>
    public bool Rated { get; init; }

    /// <summary>Reads an <c>ask</c> command to a named player; false for anything else, including a global request.</summary>
    public static bool TryParse(string line, out GgsAsk ask)
    {
        ask = null!;
        Match m = AskRegex().Match(line);
        if (!m.Success || !GgsMatchType.TryParse(m.Groups[1].Value, out GgsMatchType type))
        {
            return false;
        }

        string[] words = m.Groups[2].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length is 0 or > 3 || (words.Length == 1 && ClockWordRegex().IsMatch(words[0])))
        {
            return false;
        }

        GgsClock? asker = words.Length > 1 ? FullClock(words[0]) : null;
        ask = new GgsAsk(type, asker, words.Length > 2 ? FullClock(words[1]) : asker, words[^1]);
        return true;
    }

    // An empty extension means the server's default, not zero.
    private static GgsClock? FullClock(string text) =>
        !text.EndsWith('/') && GgsClock.TryParse(text, out GgsClock clock) ? clock : null;

    [GeneratedRegex(@"^\s*(?:tell|t)\s+/os\s+ask\s+(\S+)((?:\s+\S+)+)\s*$")]
    private static partial Regex AskRegex();

    [GeneratedRegex(@"^[\d:/,.N]+$")]
    private static partial Regex ClockWordRegex();
}

/// <summary>What is known about a request when a formula is evaluated.</summary>
/// <param name="StoredGames">Stored games between the two players, or null when unknown.</param>
public sealed record GgsFormulaFacts(GgsAsk Ask, bool Rated, int? StoredGames)
{
    /// <summary>The rating of the formula's owner in this type of game, or null when unknown.</summary>
    public GgsRating? OwnerRating { get; init; }

    public GgsRating? AskerRating { get; init; }
}

/// <summary>
/// A GGS request formula (<c>dform</c>/<c>aform</c>, GGS help "formula"), read the way the server reads it
/// (VC_Formula.C): <c>&amp;</c> and <c>|</c> have the same precedence and every binary operator groups to the right, so
/// <c>a &amp; b | c</c> is <c>a &amp; (b | c)</c>. "My" values (<c>mt1</c>) are those of the formula's owner, the player asked.
/// Values only the server knows (<c>rnd</c>, <c>playing</c>, ratings not looked up) are unknown, and so is a result that
/// depends on them.
/// </summary>
public sealed partial class GgsFormula
{
    private const string NewGame = "it is a new game";

    private readonly Node _root;

    private GgsFormula(Node root, IReadOnlyList<long> integers)
    {
        _root = root;
        Integers = integers;
    }

    /// <summary>The whole numbers in the formula, where its answer can change with a clock or a number of discs.</summary>
    public IReadOnlyList<long> Integers { get; }

    public static bool TryParse(string text, out GgsFormula formula)
    {
        formula = null!;
        var tokens = new List<string>();
        int at = 0;
        text = text.Trim();
        while (at < text.Length)
        {
            Match m = TokenRegex().Match(text, at);
            if (!m.Success)
            {
                return false;
            }

            tokens.Add(m.Groups[1].Value);
            at += m.Length;
        }

        var parser = new Parser(tokens);
        if (parser.Parse() is not { } root)
        {
            return false;
        }

        formula = new GgsFormula(root, [.. tokens
            .Select(t => long.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out long n) ? n : -1)
            .Where(n => n >= 0)
            .Distinct()]);
        return true;
    }

    /// <summary>True, false, or null when it depends on something only the server knows.</summary>
    public bool? Evaluate(GgsFormulaFacts facts) => Eval(_root, facts) as bool?;

    /// <summary>
    /// Why the formula is true, one entry for each condition that is enough by itself; empty when it is not known to be true.
    /// </summary>
    public IReadOnlyList<string> Reasons(GgsFormulaFacts facts) =>
        Evaluate(facts) == true ? [.. Explain(_root, true, facts).Distinct()] : [];

    // ---- evaluation -------------------------------------------------------------------------------------------

    /// <summary>A bool, long, double or char, or null when unknown.</summary>
    private static object? Eval(Node node, GgsFormulaFacts facts)
    {
        if (node.Literal is not null)
        {
            return node.Literal;
        }

        if (node.Args.Length == 0)
        {
            return Variable(node.Op, facts);
        }

        if (node.Op is "md" or "od")
        {
            return !facts.Rated ? 0.0
                : facts is { OwnerRating: { } owner, AskerRating: { } asker } && Eval(node.Args[0], facts) is double result
                    ? node.Op == "md" ? RatingChange(result, owner, asker) : RatingChange(result, asker, owner)
                    : null;
        }

        object? a = Eval(node.Args[0], facts);
        if (node.Args.Length == 1)
        {
            return (node.Op, a) switch
            {
                ("!", bool b) => !b,
                ("-", long i) => -i,
                ("-", double r) => -r,
                _ => null,
            };
        }

        object? c = Eval(node.Args[1], facts);
        return node.Op switch
        {
            "&" => a is false || c is false ? false : a is true && c is true ? true : null,
            "|" => a is true || c is true ? true : a is false && c is false ? false : null,
            _ => (a, c) switch
            {
                (long x, long y) => Compare(node.Op, x.CompareTo(y)) ?? Arithmetic(node.Op, x, y),
                (double x, double y) => Compare(node.Op, x.CompareTo(y)) ?? Arithmetic(node.Op, x, y),
                (bool x, bool y) => Compare(node.Op, x.CompareTo(y)),
                (char x, char y) => Compare(node.Op, x.CompareTo(y)),
                _ => null,
            },
        };
    }

    /// <summary>
    /// What a player's rating gains with a result in discs, as the server computes it (RegularBoardGame::score and
    /// Rating::rate: Glicko, with K at least 16).
    /// </summary>
    internal static double RatingChange(double result, GgsRating player, GgsRating opponent)
    {
        double score = 0.5 + result * 0.75 * 0.5 / (1 + Math.Abs(result) * 0.75);
        const double p = 0.00001007241561756780, q = 0.00575646273248511421;
        double f = 1 / Math.Sqrt(1 + p * opponent.Deviation * opponent.Deviation);
        double expected = 1 / (1 + Math.Pow(10, -(player.Rating - opponent.Rating) * f / 400));
        double k = 1 / (player.Deviation * player.Deviation) + q * q * f * f * expected * (1 - expected);
        return 2 * Math.Max(16, q * f / k) * (score - expected);
    }

    private static object? Compare(string op, int order) => op switch
    {
        "==" => order == 0,
        "!=" => order != 0,
        "<" => order < 0,
        "<=" => order <= 0,
        ">" => order > 0,
        ">=" => order >= 0,
        _ => null,
    };

    private static object? Arithmetic(string op, long x, long y) => op switch
    {
        "+" => x + y,
        "-" => x - y,
        "*" => x * y,
        "/" when y != 0 => x / y,
        "%" when y != 0 => x % y,
        _ => null,
    };

    private static object? Arithmetic(string op, double x, double y) => op switch
    {
        "+" => x + y,
        "-" => x - y,
        "*" => x * y,
        "/" when y != 0 => x / y,
        _ => null,
    };

    private static object? Variable(string name, GgsFormulaFacts facts)
    {
        GgsMatchType type = facts.Ask.Type;
        if (name.Length == 3 && name[0] is 'm' or 'o' && char.IsAsciiDigit(name[^1]))
        {
            GgsClock? clock = name[0] == 'm' ? facts.Ask.OpponentClock : facts.Ask.AskerClock;
            if (clock is null)
            {
                return null;
            }

            GgsClockPeriod period = name[2] switch { '1' => clock.Initial, '2' => clock.Increment, _ => clock.Extension };
            return name[1] switch
            {
                't' => (long)period.Time.TotalSeconds,
                'm' => (long)period.Moves,
                _ => !period.Not,
            };
        }

        return name switch
        {
            "synchro" => type.Synchro,
            "rand" => type.Random,
            "komi" => type.Komi,
            "anti" => type.Anti,
            "rated" => facts.Rated,
            "saved" => false,
            "mr" => facts.OwnerRating?.Rating,
            "or" => facts.AskerRating?.Rating,
            "stored" => facts.StoredGames is int stored ? (long)stored : null,
            "size" => (long)type.Size,
            "discs" => type.Random ? (long)type.RandomDiscs : -1L,
            // The colour in the type is the asker's.
            "oc" => type.Color is char own ? char.ToUpperInvariant(own) : '?',
            "mc" => type.Color switch { 'b' => 'W', 'w' => 'B', _ => '?' },
            _ => null,
        };
    }

    // ---- explanation ------------------------------------------------------------------------------------------

    /// <summary>Why <paramref name="node"/> has the value <paramref name="want"/> (it does): alternatives, each enough.</summary>
    private static List<string> Explain(Node node, bool want, GgsFormulaFacts facts)
    {
        switch (node.Op)
        {
            case "!":
                return Explain(node.Args[0], !want, facts);

            case "&" or "|" when (node.Op == "|") == want:
                return [.. node.Args.Where(a => Eval(a, facts) is bool b && b == want).SelectMany(a => Explain(a, want, facts))];

            case "&" or "|":
                List<string> all = [.. node.Args.Select(a => string.Join(" or ", Explain(a, want, facts))).Distinct()];
                // Every request Stello makes is for a new game, so that alone says nothing.
                if (all.Count > 1)
                {
                    all.Remove(NewGame);
                }

                // "a and (b, or c)" reads better as the alternatives when only one part is left.
                return all.Count == 1 && node.Args.FirstOrDefault(a => string.Join(" or ", Explain(a, want, facts)) == all[0]) is { } only
                    ? Explain(only, want, facts)
                    : [string.Join(" and ", all)];

            // ml1 == F
            case "==" or "!=" when node.Args[1].Literal is bool literal:
                return Explain(node.Args[0], (node.Op == "==") == want == literal, facts);

            default:
                return [Describe(node, want, facts)];
        }
    }

    private static string Describe(Node node, bool want, GgsFormulaFacts facts)
    {
        if (node.Literal is bool)
        {
            return "every request is refused";
        }

        if (node.Args.Length == 0)
        {
            return (node.Op, want) switch
            {
                ("rated", true) => "the game is rated",
                ("rated", false) => "the game is unrated",
                ("synchro", true) => "it is a synchro game",
                ("synchro", false) => "it is not a synchro game",
                ("rand", true) => "it is a random-start game",
                ("rand", false) => "it is not a random-start game",
                ("komi", true) => "it is a komi game",
                ("komi", false) => "it is not a komi game",
                ("anti", true) => "it is an anti game",
                ("anti", false) => "it is not an anti game",
                ("saved", true) => "it is a stored game",
                ("saved", false) => NewGame,
                _ => want ? node.ToString() : $"!{node}",
            };
        }

        if (!facts.Rated && node.Uses("md", "od"))
        {
            return "the game is unrated, so no rating points are at stake";
        }

        string? op = (node.Op, want) switch
        {
            ("==", true) or ("!=", false) => "is",
            ("!=", true) or ("==", false) => "is not",
            ("<", true) or (">=", false) => "is under",
            ("<=", true) or (">", false) => "is at most",
            (">", true) or ("<=", false) => "is over",
            (">=", true) or ("<", false) => "is at least",
            _ => null,
        };
        if (op is null || node.Args.Length != 2 || Name(node.Args[0].Op) is not { } left)
        {
            return want ? node.ToString() : $"!({node})";
        }

        Node right = node.Args[1];
        bool time = node.Args[0].Op is ['m' or 'o', 't', _];
        if (node.Args[0].Op is "mc" or "oc" && right.Literal is '?')
        {
            return op == "is" ? "no colour is chosen" : "a colour is chosen";
        }

        if (node.Args[0].Op == "discs" && !facts.Ask.Type.Random)
        {
            return "it is not a random-start game";
        }

        string Show(object? value) => time && value is long s
            ? GgsTime.Format(TimeSpan.FromSeconds(s))
            : value is double d ? d.ToString("0.#", CultureInfo.InvariantCulture)
            : Convert.ToString(value, CultureInfo.InvariantCulture)!;
        return $"{left} ({Show(Eval(node.Args[0], facts))}) {op} {Name(right.Op) ?? Show(Eval(right, facts))}";
    }

    private static string? Name(string variable) => variable switch
    {
        "mr" => "their rating",
        "or" => "your rating",
        "md" => "their rating change",
        "od" => "your rating change",
        "size" => "the board size",
        "discs" => "the number of random discs",
        "stored" => "the number of stored games between you",
        "mc" => "their colour",
        "oc" => "your colour",
        "mt1" => "their initial time",
        "mt2" => "their increment",
        "mt3" => "their extension",
        "ot1" => "your initial time",
        "ot2" => "your increment",
        "ot3" => "your extension",
        _ => null,
    };

    // ---- parsing ----------------------------------------------------------------------------------------------

    /// <summary>A literal, a variable (no arguments), a function, or an operator with one or two arguments.</summary>
    private sealed record Node(string Op, Node[] Args, object? Literal = null)
    {
        public bool Uses(params ReadOnlySpan<string> names)
        {
            if (names.Contains(Op))
            {
                return true;
            }

            foreach (Node arg in Args)
            {
                if (arg.Uses(names))
                {
                    return true;
                }
            }

            return false;
        }

        public override string ToString() => Args.Length switch
        {
            0 => Op,
            1 => $"{Op}({Args[0]})",
            _ => $"({Args[0]} {Op} {Args[1]})",
        };
    }

    private sealed class Parser(List<string> tokens)
    {
        // The server allows a depth of 256; the text comes from another user, so never recurse without a limit.
        private const int MaxDepth = 1500;

        private int _at;
        private int _depth;

        public Node? Parse() => Or() is { } root && _at == tokens.Count ? root : null;

        private Node? Or() => Binary(Comparison, Or, "|", "&");

        private Node? Comparison() => Binary(Sum, Comparison, "==", "!=", "<=", ">=", "<", ">");

        private Node? Sum() => Binary(Product, Sum, "+", "-");

        // As in the server, the right side of * is a whole sum: 2 * 3 + 4 is 2 * (3 + 4).
        private Node? Product() => Binary(Unary, Sum, "*", "/", "%");

        private Node? Binary(Func<Node?> first, Func<Node?> rest, params ReadOnlySpan<string> operators)
        {
            if (++_depth > MaxDepth)
            {
                return null;
            }

            Node? left = first();
            if (left is not null && _at < tokens.Count && operators.Contains(tokens[_at]))
            {
                string op = tokens[_at++];
                left = rest() is { } right ? new Node(op, [left, right]) : null;
            }

            _depth--;
            return left;
        }

        private Node? Unary()
        {
            if (_at >= tokens.Count || _depth > MaxDepth)
            {
                return null;
            }

            string token = tokens[_at++];
            switch (token)
            {
                case "+":
                    return Nested(Unary);
                case "-" or "!":
                    return Nested(Unary) is { } operand ? new Node(token, [operand]) : null;
                case "(":
                    return Closed(Or());
                case "md" or "od" or "rnd" or "playing":
                    return Take("(") && Closed(Or()) is { } argument ? new Node(token, [argument]) : null;
                case "T" or "F":
                    return new Node(token, [], token == "T");
                case "B" or "W" or "?":
                    return new Node(token, [], token[0]);
            }

            if (char.IsAsciiLetterLower(token[0]))
            {
                return new Node(token, []);
            }

            if (long.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out long integer))
            {
                return new Node(token, [], integer);
            }

            return double.TryParse(token, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double real)
                ? new Node(token, [], real)
                : null;
        }

        private Node? Nested(Func<Node?> parse)
        {
            _depth++;
            Node? node = parse();
            _depth--;
            return node;
        }

        private Node? Closed(Node? inner) => inner is not null && Take(")") ? inner : null;

        private bool Take(string token)
        {
            if (_at < tokens.Count && tokens[_at] == token)
            {
                _at++;
                return true;
            }

            return false;
        }
    }

    [GeneratedRegex(@"\G([a-z]+\d?|\d*\.\d+|\d+\.?|[<>=!]=|[-+*/%<>!&|()TFBW?])\s*")]
    private static partial Regex TokenRegex();
}
