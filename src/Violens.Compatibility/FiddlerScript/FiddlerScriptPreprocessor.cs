using System.Text;
using System.Text.RegularExpressions;

namespace Violens.Compatibility.FiddlerScript;

/// <summary>
/// Rewrites JScript.NET-only syntax in a <c>CustomRules.js</c> into
/// ECMAScript Jint can parse, with narrow regex passes that leave ternaries,
/// object literals and <c>case</c> labels alone. Enough for Clearinet's
/// SampleRules.js and the fiddlerbook.com cookbook. Known gap: an object
/// literal value that's a bare identifier (<c>{a: 1, name: x}</c>) can be
/// mistaken for a parameter type annotation.
/// </summary>
public static class FiddlerScriptPreprocessor
{
    // JScript.NET imports. Jint resolves full .NET names without them, and
    // they aren't valid here, so the line is dropped.
    private static readonly Regex ImportLine = new(@"^\s*import\s+[\w.]+\s*;\s*$", RegexOptions.Multiline | RegexOptions.Compiled);

    // Attribute blocks ([RulesOption(...)] and so on) on their own lines.
    // Not valid JS, so stripped; the scanner reads them first. Only a bracket
    // group alone on its line(s) matches, never an array literal.
    private static readonly Regex AttributeBlock = new(@"^[ \t]*\[[^\]]*\][ \t]*\r?\n", RegexOptions.Multiline | RegexOptions.Compiled);

    private const string KnownAttributeNames =
        "RulesOption|RulesString|RulesStringValue|BindPref|ToolsAction|ContextAction|BindUIColumn|BindUITab|QuickLinkMenu|QuickLinkItem";

    private const string Modifiers = @"(?:(?:public|private|protected|internal|static)[ \t]+)*";

    // Attribute arguments: anything but parentheses, or quoted strings (which
    // may contain parentheses, as User-Agent strings do).
    private const string AttributeArguments = @"(?:[^()""'\r\n]|""(?:[^""\\\r\n]|\\.)*""|'(?:[^'\\\r\n]|\\.)*')*";

    // Fiddler's own SampleRules.js style: the attribute alone on its line,
    // without brackets, often carrying the member's modifiers
    // (`public static RulesOption("Hide 304s")` above `var m_Hide304s: boolean`).
    private static readonly Regex BareAttributeLine = new(
        $@"^(?<indent>[ \t]*){Modifiers}(?<attr>(?:{KnownAttributeNames})[ \t]*\({AttributeArguments}\))[ \t]*;?[ \t]*(?://[^\r\n]*)?(?<eol>\r?\n)",
        RegexOptions.Multiline | RegexOptions.Compiled);

    // A stack of bare attribute lines (blank lines allowed between) and the
    // `var` / `function` declaration they decorate.
    private static readonly Regex BareAttributeStackThenDeclaration = new(
        $@"(?<stack>(?:^[ \t]*{Modifiers}(?:{KnownAttributeNames})[ \t]*\({AttributeArguments}\)[ \t]*;?[ \t]*(?://[^\r\n]*)?\r?\n(?:[ \t]*\r?\n)*)+)" +
        $@"^(?<indent>[ \t]*){Modifiers}(?<kind>var|function)\b",
        RegexOptions.Multiline | RegexOptions.Compiled);

    // `public static var NAME: TYPE = VALUE;` becomes `static NAME = VALUE;`.
    private static readonly Regex StaticFieldDeclaration = new(
        @"\b(?:(?:public|private|protected|internal)\s+)?static\s+var\s+(\w+)(?:\s*:\s*[\w.\[\]<>]+)?",
        RegexOptions.Compiled);

    // `public static function Name(` becomes the class method `static Name(`.
    private static readonly Regex StaticMethodKeyword = new(
        @"\b(?:(?:public|private|protected|internal)\s+)?static\s+function\s+",
        RegexOptions.Compiled);

    // Free functions outside Handlers parse as they are; only their type
    // annotations need stripping, below.

    // Return-type annotation: `): Type {` -- specific enough (closing paren,
    // colon, bare dotted type, opening brace) not to collide with a
    // ternary or object literal, which don't have this exact shape.
    private static readonly Regex ReturnTypeAnnotation = new(@"\)\s*:\s*[\w.\[\]<>]+\s*(?=\{)", RegexOptions.Compiled);

    // `var NAME: TYPE` (not already caught by StaticFieldDeclaration above,
    // which is scoped to the `static var` field-declaration case) -- a
    // plain local variable declaration inside a function body.
    private static readonly Regex VarDeclarationAnnotation = new(@"\bvar\s+(\w+)\s*:\s*[\w.\[\]<>]+", RegexOptions.Compiled);

    // `(NAME: Type` or `, NAME: Type` followed by `,` or `)`, kept narrow to
    // avoid object literals.
    private static readonly Regex ParameterTypeAnnotation = new(
        @"(?<=[(,])(\s*)(\w+)\s*:\s*[A-Za-z_][\w.]*(?:\[\])?\s*(?=[,)])",
        RegexOptions.Compiled);

    public static string Transpile(string jScriptDotNetSource)
    {
        var text = jScriptDotNetSource;

        text = ImportLine.Replace(text, string.Empty);
        text = NormalizeAttributes(text);
        text = AttributeBlock.Replace(text, string.Empty);
        text = StaticFieldDeclaration.Replace(text, "static $1");
        text = StaticMethodKeyword.Replace(text, "static ");
        text = ReturnTypeAnnotation.Replace(text, ")");
        text = VarDeclarationAnnotation.Replace(text, "var $1");
        text = ParameterTypeAnnotation.Replace(text, "$1$2");
        text = QualifyHandlersMembers(text);

        return text;
    }

    /// <summary>
    /// Rewrites bracketless attributes (<c>public static RulesOption("x")</c>
    /// on its own line, as in Fiddler's SampleRules.js) into the bracketed
    /// form, and makes the declaration they decorate <c>public static</c>,
    /// as JScript.NET applies the attribute line's modifiers to it.
    /// </summary>
    internal static string NormalizeAttributes(string source) =>
        BareAttributeStackThenDeclaration.Replace(source, m =>
        {
            var stack = BareAttributeLine.Replace(m.Groups["stack"].Value, "${indent}[${attr}]${eol}");
            return $"{stack}{m.Groups["indent"].Value}public static {m.Groups["kind"].Value}";
        });

    /// <summary>
    /// JScript.NET resolves a <c>Handlers</c> static member by its bare name
    /// inside the class (<c>if (m_Hide304s)</c>); an ES6 class doesn't, so
    /// bare references to static members become <c>Handlers.name</c>. Locals
    /// and parameters of the same name in a method are left alone.
    /// </summary>
    internal static string QualifyHandlersMembers(string source)
    {
        var tokens = FiddlerScriptLexer.Tokenize(source);

        var classIndex = -1;
        for (var i = 0; i + 2 < tokens.Count; i++)
        {
            if (tokens[i].Text == "class" && tokens[i + 1].Text == "Handlers" && tokens[i + 2].Text == "{")
            {
                classIndex = i + 2;
                break;
            }
        }

        if (classIndex < 0)
        {
            return source;
        }

        var classEnd = MatchingClose(tokens, classIndex);

        // Pass 1: the class's static members and the regions whose code can
        // reference them (method bodies and field initializers). A JScript.NET
        // class-level `var x` / `function f(` (an instance member there)
        // becomes static too, the only kind Handlers can use here.
        var members = new HashSet<string>(StringComparer.Ordinal);
        var regions = new List<(int Start, int End, HashSet<string> Locals)>();
        var edits = new List<(int Start, int Length, string Replacement)>();
        var t = classIndex + 1;
        while (t < classEnd)
        {
            while (t < classEnd && tokens[t].Text is "public" or "private" or "protected" or "internal"
                && t + 1 < classEnd && tokens[t + 1].Kind == FiddlerScriptLexer.TokenKind.Identifier)
            {
                edits.Add((tokens[t].Start, tokens[t].Length, string.Empty));
                t++;
            }

            var introducer = tokens[t].Text;
            var isStatic = introducer is "static" or "var" or "function"
                && t + 1 < classEnd && tokens[t + 1].Kind == FiddlerScriptLexer.TokenKind.Identifier;
            if (isStatic && introducer != "static")
            {
                edits.Add((tokens[t].Start, tokens[t].Length, "static"));
            }

            var nameIndex = isStatic ? t + 1 : t;
            var name = tokens[nameIndex];
            var next = nameIndex + 1 < classEnd ? tokens[nameIndex + 1].Text : null;

            if (name.Kind == FiddlerScriptLexer.TokenKind.Identifier && next == "(")
            {
                if (isStatic)
                {
                    members.Add(name.Text);
                }

                var paramsClose = MatchingClose(tokens, nameIndex + 1);
                var bodyOpen = paramsClose + 1;
                if (bodyOpen < classEnd && tokens[bodyOpen].Text == "{")
                {
                    var bodyClose = MatchingClose(tokens, bodyOpen);
                    var locals = new HashSet<string>(StringComparer.Ordinal);
                    for (var p = nameIndex + 2; p < paramsClose; p++)
                    {
                        if (tokens[p].Kind == FiddlerScriptLexer.TokenKind.Identifier)
                        {
                            locals.Add(tokens[p].Text);
                        }
                    }

                    CollectLocalDeclarations(tokens, bodyOpen + 1, bodyClose, locals);
                    regions.Add((bodyOpen + 1, bodyClose, locals));
                    t = bodyClose + 1;
                    continue;
                }

                t = paramsClose + 1;
                continue;
            }

            if (isStatic && name.Kind == FiddlerScriptLexer.TokenKind.Identifier && next is "=" or ";")
            {
                members.Add(name.Text);
                var end = nameIndex + 1;
                while (end < classEnd && tokens[end].Text != ";")
                {
                    end = tokens[end].Text is "(" or "[" or "{" ? MatchingClose(tokens, end) + 1 : end + 1;
                }

                if (next == "=")
                {
                    regions.Add((nameIndex + 2, end, new HashSet<string>(StringComparer.Ordinal)));
                }

                t = end + 1;
                continue;
            }

            t++;
        }

        // Pass 2: qualify bare references.
        foreach (var (start, end, locals) in regions)
        {
            for (var i = start; i < end; i++)
            {
                var token = tokens[i];
                if (token.Kind != FiddlerScriptLexer.TokenKind.Identifier
                    || !members.Contains(token.Text)
                    || locals.Contains(token.Text))
                {
                    continue;
                }

                var previous = tokens[i - 1].Text;
                var following = i + 1 < tokens.Count ? tokens[i + 1].Text : null;
                var isMemberAccess = previous == ".";
                var isObjectKey = following == ":" && previous is "{" or ",";
                if (isMemberAccess || isObjectKey)
                {
                    continue;
                }

                edits.Add((token.Start, 0, "Handlers."));
            }
        }

        if (edits.Count == 0)
        {
            return source;
        }

        var sb = new StringBuilder(source);
        foreach (var (start, length, replacement) in edits.OrderByDescending(e => e.Start))
        {
            sb.Remove(start, length).Insert(start, replacement);
        }

        return sb.ToString();
    }
    private static void CollectLocalDeclarations(List<FiddlerScriptLexer.Token> tokens, int start, int end, HashSet<string> locals)
    {
        for (var i = start; i + 1 < end; i++)
        {
            var text = tokens[i].Text;
            if (text is "var" or "let" or "const" or "function"
                && tokens[i + 1].Kind == FiddlerScriptLexer.TokenKind.Identifier)
            {
                locals.Add(tokens[i + 1].Text);
            }
            else if (text == "catch" && tokens[i + 1].Text == "(" && i + 2 < end
                && tokens[i + 2].Kind == FiddlerScriptLexer.TokenKind.Identifier)
            {
                locals.Add(tokens[i + 2].Text);
            }
        }
    }

    /// <summary>The index of the bracket closing the one at <paramref name="open"/> (or the last token if unbalanced).</summary>
    private static int MatchingClose(List<FiddlerScriptLexer.Token> tokens, int open)
    {
        var depth = 0;
        for (var i = open; i < tokens.Count; i++)
        {
            switch (tokens[i].Text)
            {
                case "(" or "[" or "{":
                    depth++;
                    break;
                case ")" or "]" or "}":
                    depth--;
                    if (depth == 0)
                    {
                        return i;
                    }

                    break;
            }
        }

        return tokens.Count - 1;
    }
}
