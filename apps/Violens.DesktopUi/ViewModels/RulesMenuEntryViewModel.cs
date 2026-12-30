namespace Violens.DesktopUi.ViewModels;

/// <summary>
/// A checkable Rules menu entry: a <c>RulesOption</c> toggle or one choice of
/// a <c>RulesString</c>. Radio entries show a dot instead of a checkmark.
/// </summary>
public sealed class RulesMenuEntryViewModel : ViewModelBase
{
    private readonly Action<bool> _onCheckedChanged;
    private bool _isChecked;
    private bool _suppressCallback;

    public RulesMenuEntryViewModel(string header, bool initialChecked, Action<bool> onCheckedChanged, bool isRadio = false)
    {
        Header = header;
        _isChecked = initialChecked;
        _onCheckedChanged = onCheckedChanged;
        IsRadio = isRadio;
    }

    /// <summary>The text, with Fiddler's <c>&amp;</c> access keys turned into Avalonia's <c>_</c>.</summary>
    public string Header { get; }

    public bool IsRadio { get; }

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (_isChecked == value)
            {
                return;
            }

            _isChecked = value;
            RaisePropertyChanged();

            if (!_suppressCallback)
            {
                _onCheckedChanged(value);
            }
        }
    }

    /// <summary>Updates the checkmark without running the callback, for clearing radio siblings.</summary>
    public void SetCheckedWithoutNotifying(bool value)
    {
        if (_isChecked == value)
        {
            return;
        }

        _suppressCallback = true;
        try
        {
            IsChecked = value;
        }
        finally
        {
            _suppressCallback = false;
        }
    }
}

/// <summary>A Rules submenu: a <c>RulesString</c>, or <c>RulesOption</c>s sharing a submenu name.</summary>
public sealed class RulesSubmenuViewModel(string header)
{
    public string Header { get; } = header;

    /// <summary><see cref="RulesMenuEntryViewModel"/>s and <see cref="RulesMenuSeparator"/>s.</summary>
    public List<object> Children { get; } = [];
}

/// <summary>A separator line in the Rules menu (<c>RulesOption</c>'s fourth argument).</summary>
public sealed class RulesMenuSeparator
{
    public static RulesMenuSeparator Instance { get; } = new();

    private RulesMenuSeparator()
    {
    }
}