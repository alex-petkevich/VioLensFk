using Avalonia.Media;
using Violens.AppCore.Compare;

namespace Violens.DesktopUi.ViewModels;

/// <summary>
/// One row of the Compare Sessions window: a line from each side (or a gap),
/// with line numbers and colours. In a changed row, the part of each line
/// that differs is split out (<see cref="LeftChanged"/>, <see cref="RightChanged"/>)
/// so it can be highlighted.
/// </summary>
public sealed class CompareRow
{
    // Immutable brushes: rows are built off the UI thread. Picked for the
    // theme in use when the comparison is made.
    private static readonly IBrush DarkRemoved = Solid("#3D1F27");
    private static readonly IBrush DarkAdded = Solid("#173A2A");
    private static readonly IBrush DarkChanged = Solid("#2E2A17");
    private static readonly IBrush DarkGap = Solid("#0E111C");
    private static readonly IBrush DarkHighlight = Solid("#6B5A1A");
    private static readonly IBrush LightRemoved = Solid("#FDE2E4");
    private static readonly IBrush LightAdded = Solid("#DDF4E4");
    private static readonly IBrush LightChanged = Solid("#FFF5CC");
    private static readonly IBrush LightGap = Solid("#EBEBEB");
    private static readonly IBrush LightHighlight = Solid("#FFD966");

    public static IBrush RemovedBrush => AppThemes.IsLight ? LightRemoved : DarkRemoved;
    public static IBrush AddedBrush => AppThemes.IsLight ? LightAdded : DarkAdded;
    public static IBrush ChangedBrush => AppThemes.IsLight ? LightChanged : DarkChanged;
    public static IBrush GapBrush => AppThemes.IsLight ? LightGap : DarkGap;

    /// <summary>The differing part of a changed line.</summary>
    public static IBrush HighlightBrush => AppThemes.IsLight ? LightHighlight : DarkHighlight;

    private static IBrush Solid(string color) => new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.Parse(color));

    public required DiffKind Kind { get; init; }
    public string LeftNumber { get; init; } = string.Empty;
    public string LeftBefore { get; init; } = string.Empty;
    public string LeftChanged { get; init; } = string.Empty;
    public string LeftAfter { get; init; } = string.Empty;
    public IBrush LeftBackground { get; init; } = Brushes.Transparent;
    public string RightNumber { get; init; } = string.Empty;
    public string RightBefore { get; init; } = string.Empty;
    public string RightChanged { get; init; } = string.Empty;
    public string RightAfter { get; init; } = string.Empty;
    public IBrush RightBackground { get; init; } = Brushes.Transparent;

    public static CompareRow From(DiffRow row)
    {
        var left = row.Left ?? string.Empty;
        var right = row.Right ?? string.Empty;
        var leftNumber = row.LeftNumber?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
        var rightNumber = row.RightNumber?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;

        switch (row.Kind)
        {
            case DiffKind.Changed:
                var (start, leftLength, rightLength) = TextDiff.ChangedRange(left, right);
                return new CompareRow
                {
                    Kind = row.Kind,
                    LeftNumber = leftNumber,
                    LeftBefore = left[..start],
                    LeftChanged = left.Substring(start, leftLength),
                    LeftAfter = left[(start + leftLength)..],
                    LeftBackground = ChangedBrush,
                    RightNumber = rightNumber,
                    RightBefore = right[..start],
                    RightChanged = right.Substring(start, rightLength),
                    RightAfter = right[(start + rightLength)..],
                    RightBackground = ChangedBrush,
                };
            case DiffKind.Removed:
                return new CompareRow
                {
                    Kind = row.Kind,
                    LeftNumber = leftNumber,
                    LeftBefore = left,
                    LeftBackground = RemovedBrush,
                    RightBackground = GapBrush,
                };
            case DiffKind.Added:
                return new CompareRow
                {
                    Kind = row.Kind,
                    LeftBackground = GapBrush,
                    RightNumber = rightNumber,
                    RightBefore = right,
                    RightBackground = AddedBrush,
                };
            default:
                return new CompareRow
                {
                    Kind = row.Kind,
                    LeftNumber = leftNumber,
                    LeftBefore = left,
                    RightNumber = rightNumber,
                    RightBefore = right,
                };
        }
    }
}
