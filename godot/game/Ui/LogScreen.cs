using Echolot.Core;
using Echolot.Core.Game;
using Echolot.Core.Story;
using Echolot.Core.Ui;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>Logbook: port of src/ui/logbook.ts. The same plumb line as in the menus, entries on its left, the page on its right.</summary>
public sealed partial class LogScreen : Shell
{
    private readonly GameCore g;
    private readonly LogPages _pages;
    private readonly List<UiButton> _tabs = [];
    private List<LogItem> _entries = [];
    private ParagraphBlock? _below;
    private LogTab _tab;
    private TalkBlock? _playing;
    private double _until;
    private double _clock;

    /// <param name="open">Id of the entry to begin with.</param>
    public LogScreen(GameCore game, LogPages pages, string? open = null) : base(title: false)
    {
        g = game;
        _pages = pages;
        Heading = Loc.L("Logbuch", "Logbook");
        foreach (var tab in LogPages.Tabs)
        {
            var button = new UiButton(UiButton.Look.Tab, LogPages.TabName(tab), () => Show(tab));
            _tabs.Add(button);
            AddChild(button);
        }
        var start = LogPages.LastTab;
        if (open is not null)
        {
            foreach (var tab in LogPages.Tabs) if (pages.Items(tab).Exists(i => i.Id == open)) start = tab;
        }
        Show(start, open);
    }

    /// <summary>For tests.</summary>
    public LogTab Tab => _tab;

    protected override bool Listed => true;
    protected override (float Top, float Bottom) RailRange() => (HeadTop + (M.Height <= 620 ? 8 : 8.2f) * M.Rem, 0.93f * M.Height);

    private void Show(LogTab tab, string? open = null)
    {
        Quiet();
        _tab = LogPages.LastTab = tab;
        for (var i = 0; i < _tabs.Count; i++) _tabs[i].Checked = LogPages.Tabs[i] == tab;
        _entries = _pages.Items(tab);
        SetItems(_entries.Select((e, i) => new MenuItem(e.Id, e.Label, () => Open?.Enter(), Small: e.Small)), select: Math.Max(0, _entries.FindIndex(e => e.Id == open)));
        _below?.QueueFree();
        _below = _pages.Below(tab) is { } text ? new ParagraphBlock(text) { Align = 1 } : null;
        if (_below is not null) RailBody.AddChild(_below);
        if (_entries.Count > 0) Selected(Math.Max(0, _entries.FindIndex(e => e.Id == CurrentId)));
        else ShowPane(null);
        if (M.Rem > 0) Arrange();
    }

    protected override void Selected(int index)
    {
        Quiet();
        var item = _entries[index];
        var pane = new Pane();
        if (item.Entry is { } entry) pane.Add(new EntryBlock(entry));
        if (item.Talk is { } talk)
        {
            pane.Add(new TitleBlock(talk.Title));
            foreach (var line in talk.Lines)
            {
                TalkBlock block = null!;
                block = new TalkBlock(LogPages.Speaker(line.Who), line.Text, () => _ = Play(Loc.En && line.EnVoice is { } voice ? voice : line.Id, block));
                pane.Add(block);
            }
        }
        if (item.Finds is { } finds)
        {
            pane.Add(new TitleBlock(finds.Title, 0.3f)).Add(new ParagraphBlock(finds.Count) { Under = 1.3f });
            foreach (var (text, who) in finds.Finds)
            {
                pane.Add(new ParagraphBlock(text) { FontSize = 1.1f, LineHeight = 1.58f, Color = Style.Ink, Under = who is null ? 0.8f : 0.15f });
                if (who is not null) pane.Add(new ParagraphBlock(who) { FontSize = 0.88f, Under = 0.8f });
            }
        }
        ShowPane(pane);
    }

    protected override void Arrange()
    {
        base.Arrange();
        var x = LotX - 1.6f * M.Rem;
        for (var i = _tabs.Count - 1; i >= 0; i--)
        {
            _tabs[i].Fit(M);
            _tabs[i].Position = new Vector2(x - _tabs[i].Size.X, HeadTop + 5 * M.Rem).Round();
            x -= _tabs[i].Size.X + 1.1f * M.Rem;
        }
    }

    protected override float RailTail(float top)
    {
        if (_below is null) return 0;
        var r = M.Rem;
        var width = Mathf.Min(20 * r, LotX - r) - 3.2f * r;
        _below.Lay(M, width);
        _below.Position = new Vector2(LotX - r - 1.6f * r - width, top + 0.4f * r).Round();
        return _below.Size.Y + 0.8f * r;
    }

    // ---------- Recordings ----------

    /// <summary>Plays a recording; once more on the same one stops it.</summary>
    private async GameTask Play(string id, TalkBlock block)
    {
        var same = _playing == block;
        Quiet();
        if (same) return;
        _playing = block;
        block.Playing = true;
        _until = double.PositiveInfinity;
        var seconds = 0.0;
        try
        {
            if (g.Get<ISound>("sound") is { } sound) seconds = await sound.Voice(id);
        }
        catch (Exception e)
        {
            g.Warn("playing " + id, e);
        }
        if (_playing == block) _until = _clock + (seconds > 0.3 ? seconds : 1.2) + 0.2;
    }

    private void Quiet()
    {
        if (_playing is null) return;
        Silence();
        g.Get<ISound>("sound")?.StopVoice();
    }

    private void Silence()
    {
        if (GodotObject.IsInstanceValid(_playing)) _playing!.Playing = false;
        _playing = null;
    }

    public override void Tick(float real)
    {
        base.Tick(real);
        _clock += real;
        if (_playing is not null && _clock > _until) Silence();
    }

    public override void Closed() => Quiet();

    // ---------- Keys ----------

    public override bool Back() => false;

    public override bool Key(string code)
    {
        var inPage = Open is { Active: true };
        switch (code)
        {
            case "KeyJ":
                CloseSelf?.Invoke();
                return true;
            case "Tab":
                Turn(1);
                return true;
            case "Shift+Tab":
                Turn(-1);
                return true;
            case "ArrowLeft" when !inPage:
                Turn(-1);
                return true;
            default:
                return base.Key(code);
        }
    }

    private void Turn(int by)
    {
        var count = LogPages.Tabs.Count;
        var now = 0;
        for (var i = 0; i < count; i++) if (LogPages.Tabs[i] == _tab) now = i;
        Show(LogPages.Tabs[(now + by + count) % count]);
    }
}

/// <summary>Page of an entry, with the picture of its body (.entry).</summary>
public sealed partial class EntryBlock : Block
{
    private readonly List<Block> _blocks = [];
    private readonly Texture2D? _picture;

    public EntryBlock(LogEntryPage page)
    {
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
        _picture = page.Body == "sun" ? Thumbs.Disc : page.Body is { } body ? Thumbs.Of(body) : null;
        _blocks.Add(new TitleBlock(page.Title, page.Where.Length > 0 ? 0.3f : 1.3f));
        if (page.Where.Length > 0) _blocks.Add(new ParagraphBlock(page.Where) { Under = 1.3f });
        foreach (var text in page.Paragraphs) _blocks.Add(new ParagraphBlock(text) { FontSize = 1.1f, LineHeight = 1.58f, Color = Style.Ink, Under = 0.8f });
        if (page.Facts.Count > 0) _blocks.Add(new FactsBlock(page.Facts));
        if (page.Source.Length > 0) _blocks.Add(new ParagraphBlock(page.Source) { FontSize = 0.88f, Over = 1 });
        foreach (var block in _blocks) AddChild(block);
    }

    private bool Pictured => _picture is not null && M.Width > 1080;

    protected override float Arrange(float width)
    {
        var r = M.Rem;
        var height = Stack(_blocks, M, 0, Pictured ? width - 15.4f * r : _picture is null ? Mathf.Min(38 * r, width) : width);
        return Pictured ? Mathf.Max(height, 13 * r) : height;
    }

    public override void _Draw()
    {
        var side = Mathf.Round(13 * M.Rem);
        if (Pictured) DrawTextureRect(_picture, new Rect2(Size.X - side, 0, side, side), false);
    }
}

/// <summary>A line of the radio with the button that plays it (.talk).</summary>
public sealed partial class TalkBlock : Block, IStop
{
    private readonly string _who, _text;
    private readonly UiButton _button;
    private Letters _font = null!, _name = null!;
    private List<FlowLine> _lines = [];

    public TalkBlock(string who, string text, Action play)
    {
        (_who, _text) = (who, text);
        AddChild(_button = new UiButton(UiButton.Look.Play, "", play));
    }

    /// <summary>What a browser makes of the element "small".</summary>
    private const float Small = 0.833f;

    public override float Below => 1.2f;
    public override IReadOnlyList<IStop> Stops => [this];
    public bool Playing { set => _button.Checked = value; }

    public void Mark(bool on) => _button.Marked = on;

    public bool Key(string code)
    {
        if (code is not ("Enter" or "NumpadEnter" or "Space")) return false;
        _button.Press();
        return true;
    }

    protected override float Arrange(float width)
    {
        var r = M.Rem;
        _font = new Letters(Style.Text, M.Font(1));
        _name = new Letters(Style.Text, M.Font(Small));
        _button.Fit(M);
        _lines = RichText.Layout(_text, Mathf.Min(38 * r, width - 3.1f * r), _font, rich: false);
        return Mathf.Max(2.2f * r, (Small + _lines.Count) * 1.45f * r);
    }

    public override void _Draw()
    {
        float r = M.Rem, line = 1.45f * r;
        Pen.Text(this, _name, 3.1f * r, _name.Baseline(0, Small * line), _who, Style.Dim, Halo.None);
        Pen.Lines(this, _font, _lines, 3.1f * r, Small * line, line, M.Line, Style.Ink, Halo.None);
    }
}
