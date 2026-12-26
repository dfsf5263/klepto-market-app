using System.Globalization;
using System.Text;

namespace KleptoMarket.App.Game;

/// <summary>Writes text for Lua files, and reads the simple tables the game saves for addons.</summary>
public static class LuaText
{
    /// <summary>In quotes, with anything that could end the text early made safe.</summary>
    public static string Quote(string text)
    {
        var quoted = new StringBuilder("\"");
        foreach (var c in text) quoted.Append(c switch
        {
            '"' => "\\\"", '\\' => "\\\\", '\n' => "\\n", '\r' => "\\r", '\0' => "\\0", _ => c.ToString(),
        });
        return quoted.Append('"').ToString();
    }

    /// <summary>Every saved variable by name. Tables become dictionaries whose keys are text, so the first entry of a list is "1".</summary>
    public static IReadOnlyDictionary<string, object?> Read(string text)
    {
        var reader = new Reader(text);
        var saved = new Dictionary<string, object?>();
        while (reader.Name() is { } name)
        {
            reader.Need('=');
            saved[name] = reader.Value();
        }
        return saved;
    }

    private sealed class Reader(string text)
    {
        private const int Deepest = 100;
        private int _at, _depth;

        private char Next => _at < text.Length ? text[_at] : '\0';
        private FormatException Bad() => new($"Unexpected text at {_at}.");

        private void Skip()
        {
            while (_at < text.Length)
            {
                if (char.IsWhiteSpace(Next)) _at++;
                else if (Next == '-' && _at + 1 < text.Length && text[_at + 1] == '-') while (_at < text.Length && Next != '\n') _at++;
                else return;
            }
        }

        private bool Take(char c)
        {
            Skip();
            if (_at >= text.Length || Next != c) return false;
            _at++;
            return true;
        }

        public void Need(char c) { if (!Take(c)) throw Bad(); }

        private string Word(Func<char, bool> belongs)
        {
            Skip();
            var from = _at;
            while (_at < text.Length && belongs(Next)) _at++;
            return text[from.._at];
        }

        /// <summary>Null at the end of the file.</summary>
        public string? Name()
        {
            var name = Word(c => char.IsAsciiLetterOrDigit(c) || c == '_');
            return name.Length > 0 ? name : _at >= text.Length ? null : throw Bad();
        }

        public object? Value()
        {
            Skip();
            if (Next == '"') return Quoted();
            if (Next == '{') return Table();
            var word = Word(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '+' or '#');
            return word switch
            {
                "true" => true, "false" => false, "nil" => null,
                _ => double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : throw Bad(),
            };
        }

        private Dictionary<string, object?> Table()
        {
            Need('{');
            if (++_depth > Deepest) throw Bad();
            var table = new Dictionary<string, object?>();
            var place = 0;
            while (!Take('}'))
            {
                if (Take('['))
                {
                    var key = Convert.ToString(Value(), CultureInfo.InvariantCulture) ?? throw Bad();
                    Need(']');
                    Need('=');
                    table[key] = Value();
                }
                else table[(++place).ToString(CultureInfo.InvariantCulture)] = Value();
                if (!Take(',') && !Take(';'))
                {
                    Need('}');
                    break;
                }
            }
            _depth--;
            return table;
        }

        private string Quoted()
        {
            var words = new StringBuilder();
            for (_at++; Next != '"'; _at++)
            {
                if (_at >= text.Length) throw Bad();
                if (Next != '\\') { words.Append(Next); continue; }
                _at++;
                words.Append(Next switch { 'n' => '\n', 'r' => '\r', 't' => '\t', _ => Next });
            }
            _at++;
            return words.ToString();
        }
    }
}
