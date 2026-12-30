namespace Violens.Compatibility.FiddlerScript;

/// <summary>
/// A <c>[RulesOption("MenuText"[, "SubmenuName"[, isRadio[, isSplit]]])]</c>
/// on a boolean field: a checkable Rules menu item.
/// </summary>
/// <param name="FieldName">The <c>Handlers</c> field.</param>
/// <param name="MenuText">The item's text. Access-key <c>&amp;</c>s are left in as typed.</param>
/// <param name="SubmenuName">The submenu it goes in, or null for the Rules menu itself.</param>
/// <param name="IsRadio">Whether checking it unchecks the others in its submenu.</param>
public sealed record RulesMenuOption(string FieldName, string MenuText, string? SubmenuName, bool IsRadio)
{
    /// <summary>Fiddler's fourth argument: a separator line after the item.</summary>
    public bool SeparatorAfter { get; init; }

    /// <summary>Where it was declared in the script, so menus keep source order.</summary>
    public int SourcePosition { get; init; }
}
