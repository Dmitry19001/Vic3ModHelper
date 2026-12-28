using System.Text;

namespace Vic3ModManager.Essentials;

internal abstract record ScriptValue;
internal sealed record ScriptAtom(string Text) : ScriptValue;
internal sealed record ScriptEntry(string? Key, ScriptValue Value, string Raw);
internal sealed record ScriptBlock(IReadOnlyList<ScriptEntry> Entries) : ScriptValue
{
    public ScriptValue? Get(string key) => Entries.LastOrDefault(entry => entry.Key == key)?.Value;
    public string? GetAtom(string key) => (Get(key) as ScriptAtom)?.Text;
}

// Parses the assignment and block syntax used by Victoria 3's music scripts.
internal sealed class ParadoxScript
{
    private enum TokenKind { Atom, Equals, OpenBrace, CloseBrace, End }
    private readonly record struct Token(TokenKind Kind, string Text, int Line);

    private readonly string text;
    private readonly string path;
    private int position, tokenStart, previousEnd;
    private int line = 1;
    private Token current;

    private ParadoxScript(string text, string path)
    {
        this.text = text;
        this.path = path;
        current = NextToken();
    }

    public static ScriptBlock Read(string path)
    {
        var parser = new ParadoxScript(File.ReadAllText(path), path);
        return new ScriptBlock(parser.ReadEntries(nested: false));
    }

    private List<ScriptEntry> ReadEntries(bool nested)
    {
        var entries = new List<ScriptEntry>();
        while (current.Kind != TokenKind.End && current.Kind != TokenKind.CloseBrace)
        {
            int start = tokenStart;
            if (current.Kind == TokenKind.OpenBrace)
            {
                entries.Add(new ScriptEntry(null, ReadValue(), text[start..previousEnd]));
                continue;
            }

            if (current.Kind != TokenKind.Atom) throw Error("Expected a key or value.");
            string atom = current.Text;
            Advance();

            if (current.Kind == TokenKind.Equals)
            {
                Advance();
                entries.Add(new ScriptEntry(atom, ReadValue(), text[start..previousEnd]));
            }
            else
            {
                entries.Add(new ScriptEntry(null, new ScriptAtom(atom), text[start..previousEnd]));
            }
        }

        if (nested)
        {
            if (current.Kind != TokenKind.CloseBrace) throw Error("Unclosed block.");
            Advance();
        }
        else if (current.Kind != TokenKind.End)
        {
            throw Error("Unexpected closing brace.");
        }

        return entries;
    }

    private ScriptValue ReadValue()
    {
        if (current.Kind == TokenKind.OpenBrace)
        {
            Advance();
            return new ScriptBlock(ReadEntries(nested: true));
        }

        if (current.Kind != TokenKind.Atom) throw Error("Expected a value after '='.");
        var atom = new ScriptAtom(current.Text);
        Advance();
        return atom;
    }

    private void Advance()
    {
        previousEnd = position;
        current = NextToken();
    }

    private Token NextToken()
    {
        while (position < text.Length)
        {
            char character = text[position];
            if (char.IsWhiteSpace(character) || character == '\uFEFF')
            {
                if (character == '\n') line++;
                position++;
                continue;
            }

            if (character == '#')
            {
                while (position < text.Length && text[position] != '\n') position++;
                continue;
            }

            tokenStart = position;
            int tokenLine = line;
            position++;
            switch (character)
            {
                case '=': return new Token(TokenKind.Equals, "=", tokenLine);
                case '{': return new Token(TokenKind.OpenBrace, "{", tokenLine);
                case '}': return new Token(TokenKind.CloseBrace, "}", tokenLine);
                case '"': return new Token(TokenKind.Atom, ReadQuoted(tokenLine), tokenLine);
            }

            int start = position - 1;
            while (position < text.Length && !char.IsWhiteSpace(text[position]) &&
                   text[position] is not ('=' or '{' or '}' or '#' or '"'))
            {
                position++;
            }

            return new Token(TokenKind.Atom, text[start..position], tokenLine);
        }

        return new Token(TokenKind.End, string.Empty, line);
    }

    private string ReadQuoted(int tokenLine)
    {
        var raw = new StringBuilder();
        while (position < text.Length)
        {
            char character = text[position++];
            if (character == '"') return ParadoxText.Unescape(raw.ToString());
            if (character == '\n') line++;
            raw.Append(character);
            if (character == '\\' && position < text.Length)
            {
                raw.Append(text[position++]);
            }
        }

        throw new InvalidDataException($"{path}:{tokenLine}: Unterminated quoted value.");
    }

    private InvalidDataException Error(string message) => new($"{path}:{current.Line}: {message}");
}
