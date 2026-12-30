using System.Text;

namespace Violens.DesktopUi.ViewModels;

/// <summary>Converts Fiddler's Windows Forms menu text to Avalonia's.</summary>
public static class FiddlerAccessKeys
{
    /// <summary>
    /// <c>&amp;X</c> marks an access key in Windows Forms and <c>&amp;&amp;</c>
    /// is a literal ampersand; Avalonia uses <c>_X</c> and <c>__</c>.
    /// </summary>
    public static string ToAvalonia(string text)
    {
        var result = new StringBuilder(text.Length + 4);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '_')
            {
                result.Append("__");
            }
            else if (c == '&' && i + 1 < text.Length && text[i + 1] == '&')
            {
                result.Append('&');
                i++;
            }
            else if (c == '&' && i + 1 < text.Length && !char.IsWhiteSpace(text[i + 1]))
            {
                result.Append('_');
            }
            else
            {
                result.Append(c);
            }
        }

        return result.ToString();
    }
}
