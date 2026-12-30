using System.Text;

namespace Violens.Compatibility.FiddlerScript;

/// <summary>
/// A minimal JavaScript tokenizer: enough to tell code from strings,
/// comments and regex literals, so the preprocessor and scanner don't act
/// on text inside them.
/// </summary>
internal static class FiddlerScriptLexer
{
    internal enum TokenKind
    {
        Identifier,
        Punctuator,
        Literal,
    }

    internal readonly record struct Token(TokenKind Kind, int Start, int Length, string Text);

    private static readonly HashSet<string> KeywordsBeforeRegex = new(StringComparer.Ordinal)
    {
        "return", "typeof", "case", "do", "else", "in", "of", "new", "delete", "void", "throw", "instanceof",
    };

    /// <summary>Replaces every comment character except line breaks with a space, keeping offsets and line numbers.</summary>
    public static string StripComments(string source)
    {
        var sb = new StringBuilder(source);
        foreach (var (start, end) in CommentSpans(source))
        {
            for (var i = start; i < end; i++)
            {
                if (sb[i] is not ('\r' or '\n'))
                {
                    sb[i] = ' ';
                }
            }
        }

        return sb.ToString();
    }

    /// <summary>Code tokens; strings, regex and numeric literals become one <see cref="TokenKind.Literal"/> each, comments are skipped.</summary>
    public static List<Token> Tokenize(string source)
    {
        var tokens = new List<Token>();
        Scan(source, tokens, comments: null);
        return tokens;
    }

    private static List<(int Start, int End)> CommentSpans(string source)
    {
        var comments = new List<(int, int)>();
        Scan(source, tokens: null, comments);
        return comments;
    }

    private static void Scan(string s, List<Token>? tokens, List<(int, int)>? comments)
    {
        var i = 0;
        Token? last = null;

        void Emit(TokenKind kind, int start, int end)
        {
            var token = new Token(kind, start, end - start, s[start..end]);
            last = token;
            tokens?.Add(token);
        }

        while (i < s.Length)
        {
            var c = s[i];
            if (char.IsWhiteSpace(c) || c == '\uFEFF')
            {
                i++;
                continue;
            }

            if (c == '/' && i + 1 < s.Length && s[i + 1] == '/')
            {
                var start = i;
                while (i < s.Length && s[i] is not ('\r' or '\n'))
                {
                    i++;
                }

                comments?.Add((start, i));
                continue;
            }

            if (c == '/' && i + 1 < s.Length && s[i + 1] == '*')
            {
                var start = i;
                var close = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = close < 0 ? s.Length : close + 2;
                comments?.Add((start, i));
                continue;
            }

            if (c is '"' or '\'' or '`')
            {
                var start = i;
                i = SkipQuoted(s, i, c);
                Emit(TokenKind.Literal, start, i);
                continue;
            }

            if (c == '/' && RegexAllowedAfter(last))
            {
                var start = i;
                i = SkipRegex(s, i);
                Emit(TokenKind.Literal, start, i);
                continue;
            }

            if (IsIdentifierStart(c))
            {
                var start = i;
                while (i < s.Length && IsIdentifierPart(s[i]))
                {
                    i++;
                }

                Emit(TokenKind.Identifier, start, i);
                continue;
            }

            if (char.IsDigit(c))
            {
                var start = i;
                while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '.' || s[i] == '_'))
                {
                    i++;
                }

                Emit(TokenKind.Literal, start, i);
                continue;
            }

            Emit(TokenKind.Punctuator, i, i + 1);
            i++;
        }
    }

    private static bool RegexAllowedAfter(Token? previous) => previous switch
    {
        null => true,
        { Kind: TokenKind.Identifier } t => KeywordsBeforeRegex.Contains(t.Text),
        { Kind: TokenKind.Literal } => false,
        { Text: ")" or "]" or "}" } => false,
        _ => true,
    };

    private static int SkipQuoted(string s, int i, char quote)
    {
        i++;
        while (i < s.Length && s[i] != quote)
        {
            if (s[i] == '\\')
            {
                i++;
            }
            else if (quote != '`' && s[i] is '\r' or '\n')
            {
                // An unterminated string ends at the line break.
                return i;
            }

            i++;
        }

        return Math.Min(i + 1, s.Length);
    }

    private static int SkipRegex(string s, int i)
    {
        i++;
        var inClass = false;
        while (i < s.Length && s[i] is not ('\r' or '\n'))
        {
            var c = s[i];
            if (c == '\\')
            {
                i += 2;
                continue;
            }

            if (c == '[')
            {
                inClass = true;
            }
            else if (c == ']')
            {
                inClass = false;
            }
            else if (c == '/' && !inClass)
            {
                i++;
                while (i < s.Length && IsIdentifierPart(s[i]))
                {
                    i++;
                }

                return i;
            }

            i++;
        }

        return i;
    }

    private static bool IsIdentifierStart(char c) => char.IsLetter(c) || c is '_' or '$';

    private static bool IsIdentifierPart(char c) => char.IsLetterOrDigit(c) || c is '_' or '$';
}
