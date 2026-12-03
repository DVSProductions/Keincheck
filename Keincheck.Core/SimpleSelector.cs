namespace Keincheck.Core;

/// <summary>
/// One simple selector: an optional type constraint, zero or more style-class predicates
/// (<c>.class</c>), and zero or more attribute predicates, or a bare <c>#Name</c> id
/// selector; either form may end in <c>:has-text(text)</c> pseudo-classes. Matching is
/// driven through <see cref="IUiAdapter"/> so the selector engine stays framework-free.
/// </summary>
internal sealed class SimpleSelector
{
    /// <summary>The one supported pseudo-class: <c>:has-text(text)</c>.</summary>
    private const string HasText = "has-text";

    /// <summary>
    /// The attribute predicate over the accessible name (<see cref="IUiAdapter.GetAccessibleName"/>)
    /// rather than a property read: <c>[AutomationName=value]</c>.
    /// </summary>
    private const string AutomationName = "AutomationName";

    private readonly string? _typeName;
    private readonly IReadOnlyList<string> _classes;
    private readonly IReadOnlyList<(string Name, string Value)> _attributes;
    private readonly IReadOnlyList<string> _hasText;

    private SimpleSelector(
        string? typeName,
        IReadOnlyList<string> classes,
        IReadOnlyList<(string, string)> attributes,
        IReadOnlyList<string> hasText)
    {
        _typeName = typeName;
        _classes = classes;
        _attributes = attributes;
        _hasText = hasText;
    }

    /// <summary>The <c>:has-text(...)</c> arguments, in order (for tests).</summary>
    internal IReadOnlyList<string> HasTextArguments => _hasText;

    /// <summary>
    /// Parses a single simple-selector token, e.g. <c>Button</c>,
    /// <c>TextBox[Name=user]</c>, <c>#submit</c>, <c>.toolGroup</c>, <c>Button.primary</c>,
    /// <c>.a.b</c>, <c>.primary[Name=Save]</c>, <c>[Name='a b']</c>,
    /// <c>Button[AutomationName=Camera Settings]</c>, <c>Border.card:has-text(Optris.Sdk)</c>
    /// or <c>:has-text('Report a Problem')</c>.
    /// </summary>
    public static SimpleSelector Parse(string token)
    {
        token = token.Trim();
        if (token.Length == 0)
            throw new FormatException("empty simple selector");

        // Split off the pseudo-class tail (":has-text(...)..."), which always comes last. Its
        // argument may hold '.', '[' and '#', so it must go before the head is split.
        var pseudo = PseudoClassStart(token);
        var hasText = pseudo < 0 ? new List<string>() : ParsePseudoClasses(token[pseudo..]);
        var compound = pseudo < 0 ? token : token[..pseudo];

        // #Name id selector: sugar for [Name=Name] with no type constraint.
        if (compound.Length > 0 && compound[0] == '#')
        {
            var name = compound[1..];
            if (name.Length == 0)
                throw new FormatException("'#' must be followed by a name");
            return new SimpleSelector(null, Array.Empty<string>(), new[] { ("Name", name) }, hasText);
        }

        string? typeName = null;
        var classes = new List<string>();
        var attrs = new List<(string, string)>();

        // Split off the attribute tail ([...]) first; the head holds the optional type name
        // and any .class segments (e.g. "Button.primary.big" or ".toolGroup").
        var bracket = compound.IndexOf('[');
        var head = bracket < 0 ? compound : compound[..bracket];
        if (bracket >= 0)
            ParseAttributes(compound[bracket..], attrs);

        ParseHead(head, ref typeName, classes);

        if (typeName is null && classes.Count == 0 && attrs.Count == 0 && hasText.Count == 0)
            throw new FormatException($"simple selector '{token}' matches nothing");

        return new SimpleSelector(typeName, classes, attrs, hasText);
    }

    /// <summary>
    /// The index of the ':' that starts the pseudo-class tail: the first ':' outside an
    /// attribute bracket (an attribute value may contain one), or -1 when there is none.
    /// </summary>
    private static int PseudoClassStart(string token)
    {
        var depth = 0;
        char quote = '\0';
        for (var i = 0; i < token.Length; i++)
        {
            var ch = token[i];
            if (quote != '\0')
            {
                if (ch == quote)
                    quote = '\0';
                continue;
            }

            switch (ch)
            {
                case '\'' or '"' when depth > 0:
                    quote = ch;
                    break;
                case '[':
                    depth++;
                    break;
                case ']':
                    depth = Math.Max(0, depth - 1);
                    break;
                case ':' when depth == 0:
                    return i;
            }
        }
        return -1;
    }

    /// <summary>
    /// Parses a pseudo-class tail, one or more <c>:has-text(text)</c>, into its text
    /// arguments. The argument is quoted (<c>'...'</c> or <c>"..."</c>, taken literally, may
    /// contain anything but its own quote) or bare (trimmed, may contain spaces and balanced
    /// parentheses). An unknown pseudo-class, a missing or unbalanced parenthesis, an empty
    /// argument, or anything after the last <c>)</c> but another pseudo-class is a
    /// <see cref="FormatException"/>.
    /// </summary>
    private static List<string> ParsePseudoClasses(string tail)
    {
        var texts = new List<string>();
        var i = 0;
        while (i < tail.Length)
        {
            if (tail[i] != ':')
                throw new FormatException($"unexpected '{tail[i..]}' after a pseudo-class (pseudo-classes come last)");

            var nameStart = ++i;
            while (i < tail.Length && (char.IsLetterOrDigit(tail[i]) || tail[i] == '-' || tail[i] == '_'))
                i++;
            var name = tail[nameStart..i];
            if (!string.Equals(name, HasText, StringComparison.Ordinal))
                throw new FormatException($"unknown pseudo-class ':{name}' (supported: :has-text(text))");
            if (i >= tail.Length || tail[i] != '(')
                throw new FormatException(":has-text must be followed by '(text)'");

            var text = ReadArgument(tail, ref i);
            if (text.Length == 0)
                throw new FormatException(":has-text() needs a non-empty text");
            texts.Add(text);
        }
        return texts;
    }

    /// <summary>
    /// Reads the parenthesized argument whose '(' is at <paramref name="open"/> and moves
    /// <paramref name="open"/> past its closing ')'.
    /// </summary>
    private static string ReadArgument(string s, ref int open)
    {
        var start = open + 1;

        // Quoted: the first non-blank character is a quote; the text runs to the same quote.
        var q = start;
        while (q < s.Length && char.IsWhiteSpace(s[q]))
            q++;
        if (q < s.Length && s[q] is '\'' or '"')
        {
            var close = s.IndexOf(s[q], q + 1);
            if (close < 0)
                throw new FormatException($"unterminated quoted argument in '{s}'");
            var after = close + 1;
            while (after < s.Length && char.IsWhiteSpace(s[after]))
                after++;
            if (after >= s.Length || s[after] != ')')
                throw new FormatException($"expected ')' after the quoted argument in '{s}'");
            open = after + 1;
            return s[(q + 1)..close];
        }

        // Bare: up to the ')' that balances the opening one.
        var depth = 1;
        for (var k = start; k < s.Length; k++)
        {
            if (s[k] == '(')
            {
                depth++;
            }
            else if (s[k] == ')' && --depth == 0)
            {
                open = k + 1;
                return s[start..k].Trim();
            }
        }
        throw new FormatException($"unbalanced '(' in '{s}'");
    }

    /// <summary>
    /// Parses the pre-bracket head of a simple selector into an optional leading type name
    /// followed by zero or more <c>.class</c> segments. A leading <c>.</c> means no type
    /// constraint. Each class name is validated as an identifier (not treated as a type).
    /// </summary>
    private static void ParseHead(string head, ref string? typeName, List<string> classes)
    {
        head = head.Trim();
        if (head.Length == 0)
            return;

        var dot = head.IndexOf('.');

        // Leading type name (the run before the first '.'), if any.
        if (dot != 0)
        {
            var name = (dot < 0 ? head : head[..dot]).Trim();
            if (name.Length != 0)
            {
                if (!IsValidIdentifier(name))
                    throw new FormatException($"invalid type name '{name}'");
                typeName = name;
            }
        }

        if (dot < 0)
            return;

        // Remaining '.'-separated class segments. A bare/empty segment (e.g. "." or "..")
        // is malformed and throws (ControlRegistry.Query catches it to an empty result).
        foreach (var seg in head[(dot + 1)..].Split('.'))
        {
            var cls = seg.Trim();
            if (cls.Length == 0)
                throw new FormatException($"empty class name in selector '{head}'");
            if (!IsValidIdentifier(cls))
                throw new FormatException($"invalid class name '{cls}'");
            classes.Add(cls);
        }
    }

    /// <summary>Tests whether <paramref name="element"/> satisfies this simple selector.</summary>
    public bool Matches(object element, IUiAdapter ui)
    {
        if (!ui.IsControl(element))
            return false;

        if (_typeName is not null && !ui.MatchesType(element, _typeName))
            return false;

        if (_classes.Count > 0)
        {
            // The element must carry EVERY requested class (ordinal, case-sensitive).
            var present = ui.GetClasses(element);
            var set = present as ICollection<string> ?? present.ToArray();
            foreach (var cls in _classes)
            {
                if (!set.Contains(cls))
                    return false;
            }
        }

        foreach (var (name, value) in _attributes)
        {
            if (!MatchesAttribute(element, name, value, ui))
                return false;
        }

        // :has-text(...) last: it walks the subtree, the most expensive predicate. The text
        // is exactly what get_text (visibleOnly) returns for this control; every argument
        // must occur in it (ordinal, case-sensitive).
        if (_hasText.Count > 0)
        {
            var text = VisibleText.Flatten(ui, element, visibleOnly: true);
            foreach (var fragment in _hasText)
            {
                if (!text.Contains(fragment, StringComparison.Ordinal))
                    return false;
            }
        }

        return true;
    }

    private static bool MatchesAttribute(object element, string name, string value, IUiAdapter ui)
    {
        // The most common addressable attribute is Name; we also support a few other
        // commonly-queried string-ish properties generically. Reads route through the
        // adapter (which projects framework values to JSON-friendly forms); the
        // comparison is ordinal against the string projection, matching v1 behavior.
        if (string.Equals(name, "Name", StringComparison.Ordinal))
            return string.Equals(ui.GetName(element), value, StringComparison.Ordinal);

        // The accessible name, never the x:Name: an element without one never matches.
        if (string.Equals(name, AutomationName, StringComparison.Ordinal))
        {
            var accessible = ui.GetAccessibleName(element);
            return !string.IsNullOrEmpty(accessible) && string.Equals(accessible, value, StringComparison.Ordinal);
        }

        if (!ui.TryReadProperty(element, name, out var actual) || actual is null)
            return false;

        return string.Equals(actual.ToString(), value, StringComparison.Ordinal);
    }

    private static void ParseAttributes(string rest, List<(string, string)> attrs)
    {
        var i = 0;
        while (i < rest.Length)
        {
            if (rest[i] != '[')
                throw new FormatException($"expected '[' at position {i} in '{rest}'");

            var close = rest.IndexOf(']', i + 1);
            if (close < 0)
                throw new FormatException($"unterminated attribute selector in '{rest}'");

            var inner = rest[(i + 1)..close].Trim();
            var eq = inner.IndexOf('=');
            if (eq <= 0)
                throw new FormatException($"attribute selector must be [Name=value], got '[{inner}]'");

            var name = inner[..eq].Trim();
            var value = inner[(eq + 1)..].Trim();
            value = Unquote(value);

            if (name.Length == 0)
                throw new FormatException("attribute name cannot be empty");

            attrs.Add((name, value));
            i = close + 1;
        }
    }

    private static string Unquote(string s)
    {
        if (s.Length >= 2 &&
            ((s[0] == '\'' && s[^1] == '\'') || (s[0] == '"' && s[^1] == '"')))
        {
            return s[1..^1];
        }
        return s;
    }

    private static bool IsValidIdentifier(string s)
    {
        if (s.Length == 0)
            return false;
        if (!(char.IsLetter(s[0]) || s[0] == '_'))
            return false;
        foreach (var c in s)
        {
            if (!(char.IsLetterOrDigit(c) || c == '_'))
                return false;
        }
        return true;
    }
}
