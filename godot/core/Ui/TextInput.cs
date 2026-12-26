using System.Globalization;
using System.Text;

namespace Echolot.Core.Ui;

/// <summary>
/// One line of text that somebody writes: name, code, address. Stands in for the input elements of the browser. Without a keyboard
/// (<see cref="Dialing"/>) the letters are turned one by one, as on a lock.
/// </summary>
public sealed class TextInput
{
    private readonly Func<string, string> _clean;

    /// <param name="max">Greatest number of characters as people count them.</param>
    /// <param name="clean">What remains of a text after somebody has written or pasted something.</param>
    /// <param name="alphabet">Characters for turning; empty = this field can only be written with a keyboard.</param>
    public TextInput(string text, int max, Func<string, string>? clean = null, string alphabet = "")
    {
        Max = max;
        Alphabet = alphabet;
        _clean = clean ?? (t => t);
        Text = Cut(_clean(text));
        Caret = Length;
    }

    public int Max { get; }
    public string Alphabet { get; }
    public string Text { get; private set; }
    /// <summary>Before the character with this number.</summary>
    public int Caret { get; private set; }
    /// <summary>Up and down turn the character at the caret.</summary>
    public bool Dialing { get; private set; }
    /// <summary>Counts every change of text and caret.</summary>
    public int Version { get; private set; }
    public event Action? Changed;

    private int Length => new StringInfo(Text).LengthInTextElements;

    /// <summary>The text up to the caret, for measuring where it stands.</summary>
    public string BeforeCaret => Caret == 0 ? "" : Caret >= Length ? Text : new StringInfo(Text).SubstringByTextElements(0, Caret);

    /// <summary>The character that is being turned; empty behind the last one.</summary>
    public string AtCaret => Caret >= Length ? "" : new StringInfo(Text).SubstringByTextElements(Caret, 1);

    private string AfterCaret => Caret >= Length ? "" : new StringInfo(Text).SubstringByTextElements(Caret);

    private string Cut(string text)
    {
        var info = new StringInfo(text);
        return info.LengthInTextElements <= Max ? text : info.SubstringByTextElements(0, Max);
    }

    public void Put(string text)
    {
        var next = Cut(_clean(text));
        if (next == Text) return;
        Text = next;
        Caret = Length;
        Tell();
    }

    private void Tell()
    {
        Version++;
        Changed?.Invoke();
    }

    /// <summary>Typed or pasted.</summary>
    public void Insert(string text)
    {
        var plain = new StringBuilder();
        foreach (var c in text) if (!char.IsControl(c)) plain.Append(c);
        if (plain.Length == 0) return;
        var after = AfterCaret;
        var next = Cut(_clean(BeforeCaret + plain + after));
        // A pasted link becomes the code in it: then the caret stands at the end.
        Text = next;
        Caret = after.Length > 0 && next.EndsWith(after, StringComparison.Ordinal) ? Length - new StringInfo(after).LengthInTextElements : Length;
        Tell();
    }

    /// <summary>Backspace.</summary>
    public void Rub()
    {
        if (Caret == 0) return;
        var info = new StringInfo(Text);
        var after = AfterCaret;
        Caret--;
        Text = (Caret == 0 ? "" : info.SubstringByTextElements(0, Caret)) + after;
        Tell();
    }

    public void Delete()
    {
        if (Caret >= Length) return;
        var before = BeforeCaret;
        var rest = Caret + 1 >= Length ? "" : new StringInfo(Text).SubstringByTextElements(Caret + 1);
        Text = before + rest;
        Tell();
    }

    /// <summary>False = the caret already stood at this end.</summary>
    public bool Move(int by)
    {
        var next = Math.Clamp(Caret + by, 0, Dialing ? Math.Min(Length, Max - 1) : Length);
        if (next == Caret) return false;
        Caret = next;
        Version++;
        return true;
    }

    public void Dial(bool on)
    {
        if (Alphabet.Length == 0 || Dialing == on) return;
        Dialing = on;
        if (on) Caret = Length >= Max ? 0 : Length;
        Version++;
    }

    /// <summary>Another character at the caret. Behind the last one a new one begins.</summary>
    public void Turn(int by)
    {
        if (!Dialing) return;
        var i = AtCaret is { Length: 1 } c ? Alphabet.IndexOf(c[0]) : -1;
        var next = i < 0 ? (by > 0 ? 0 : Alphabet.Length - 1) : (i + by + Alphabet.Length) % Alphabet.Length;
        var before = BeforeCaret;
        var rest = Caret + 1 >= Length ? "" : new StringInfo(Text).SubstringByTextElements(Caret + 1);
        Text = before + Alphabet[next] + rest;
        Tell();
    }
}
