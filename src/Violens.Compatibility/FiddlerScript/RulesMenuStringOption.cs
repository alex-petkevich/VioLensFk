namespace Violens.Compatibility.FiddlerScript;

/// <summary>One <c>[RulesStringValue(index, "Name", "Value")]</c> choice.</summary>
/// <param name="Name">The choice's text.</param>
/// <param name="Value">What the field is set to.</param>
public sealed record RulesStringChoice(string Name, string Value);

/// <summary>
/// A <c>[RulesString("SubmenuName"[, showDisabled])]</c> on a string field,
/// with its choices: a submenu where exactly one choice is picked. Choices
/// are in source order; the index argument is ignored.
/// </summary>
/// <param name="FieldName">The <c>Handlers</c> string field.</param>
/// <param name="SubmenuName">The submenu's text.</param>
/// <param name="ShowDisabledOption">
/// Fiddler's second argument: a "Disabled" choice first, which sets the
/// field to <c>null</c>.
/// </param>
/// <param name="Choices">The choices, in source order.</param>
public sealed record RulesMenuStringOption(
    string FieldName, string SubmenuName, bool ShowDisabledOption, IReadOnlyList<RulesStringChoice> Choices)
{
    /// <summary>Where it was declared in the script, so menus keep source order.</summary>
    public int SourcePosition { get; init; }
}
