using Echolot.Core.Crew;
using Echolot.Core.Ui;
using Echolot.Game.Render;
using Godot;

namespace Echolot.Game.Ui;

/// <summary>Ice on the window or bad reception, behind everything else of the displays (.fixveil).</summary>
public sealed partial class RepairVeilPart(Repair repair) : Part
{
    private const float Fade = 0.6f;
    private readonly ShaderMaterial _look = new() { Shader = ModelMaterials.Shader("canvas_veil") };
    private float _alpha;
    private bool? _ice;

    protected override void Arrange()
    {
        Material = _look;
        Size = new Vector2(M.Width, M.Height);
        _look.SetShaderParameter("uSize", Size);
        _look.SetShaderParameter("uRem", M.Rem);
    }

    public void Refresh(float real)
    {
        // While it fades out the last look stays.
        if (repair.Kind is RepairKind.Eis or RepairKind.Blitz && _ice != (repair.Kind == RepairKind.Eis))
        {
            _ice = repair.Kind == RepairKind.Eis;
            _look.SetShaderParameter("uIce", _ice == true ? 1f : 0f);
        }
        var alpha = Mathf.MoveToward(_alpha, (float)repair.Veil, real / Fade);
        if (alpha == _alpha) return;
        _alpha = alpha;
        Visible = alpha > 0;
        Modulate = new Color(1, 1, 1, alpha);
    }

    public override void _Draw() => DrawRect(new Rect2(Vector2.Zero, Size), Colors.White);
}

/// <summary>What is broken, the line with the beat, and what to do (.fix in src/crew/ui/repair.css).</summary>
public sealed partial class RepairPart(Repair repair) : Part
{
    private const float FontSize = 1.05f, Line = FontSize * 1.4f, LineBox = 1.1f, Gap = 0.5f, Indent = 1.2f, Wide = 16;
    private static readonly Color Zone = new(237 / 255f, 230 / 255f, 214 / 255f, 0.1f), ZoneFixed = new(Zone, 0.4f);
    private Letters _title = null!, _how = null!;
    private Texture2D _back = null!;
    private IReadOnlyList<FlowLine> _lines = [];
    private string _titleText = "", _howText = "";
    private double _place = -1, _time;
    private float _lamp;
    private bool _holding, _fixed;

    protected override void Arrange()
    {
        _title = new Letters(Style.Medium, M.Font(FontSize));
        _how = new Letters(Style.Text, M.Font(FontSize));
        _back = Pen.Oval;
        _howText = "";
        _lines = [];
        Break();
    }

    private float Tall => (0.5f + Line + Gap + LineBox + Gap + Line + 0.5f) * M.Rem;

    private void Break() => _lines = _howText.Length == 0 ? [] : RichText.Layout(_howText, 60 * M.Rem, _how);

    public void Refresh(float real)
    {
        On = repair.Shown;
        if (!On) return;
        _time += real;
        MoveTo(M.Width / 2, (1 - 0.33f) * M.Height - Tall);
        var (title, how) = (repair.Title, repair.How);
        var lamp = repair.Fixed ? 1 : Lamp(_time);
        if (title == _titleText && how == _howText && Mathf.Abs(lamp - _lamp) < 0.03f && Math.Abs(repair.Place - _place) < 0.0005
            && repair.Holding == _holding && repair.Fixed == _fixed) return;
        if (how != _howText)
        {
            _howText = how;
            Break();
        }
        (_titleText, _lamp, _place, _holding, _fixed) = (title, lamp, repair.Place, repair.Holding, repair.Fixed);
        QueueRedraw();
    }

    /// <summary>@keyframes fixlamp: from full to a quarter and back within 1.2 s.</summary>
    private static float Lamp(double time) => 0.625f + 0.375f * Mathf.Cos((float)(time % 1.2 / 1.2) * Mathf.Tau);

    public override void _Draw()
    {
        float r = M.Rem, titleWidth = Indent * r + _title.Width(_titleText);
        var half = Mathf.Max(Wide * r, Mathf.Max(titleWidth, Pen.Width(_lines))) / 2 + 2.4f * r;
        DrawTextureRect(_back, new Rect2(-half, 0, 2 * half, Tall), false);

        var top = 0.5f * r;
        var left = Mathf.Round(-titleWidth / 2);
        DrawCircle(new Vector2(left + 0.3f * r, top + (0.42f * FontSize + 0.3f) * r), 0.3f * r, _fixed ? Style.Ink : new Color(Style.Sig, _lamp), true, -1, true);
        Pen.Text(this, _title, left + Indent * r, _title.Baseline(top, Line * r), _titleText, Style.Ink);

        top += (Line + Gap) * r;
        DrawBeat(new Rect2(-Wide / 2 * r, Mathf.Round(top), Wide * r, LineBox * r));
        top += (LineBox + Gap) * r;
        Pen.Lines(this, _how, _lines, 0, top, Line * r, M.Line, Style.DimHud, align: 0.5f);
    }

    private void DrawBeat(Rect2 box)
    {
        DrawRect(new Rect2(box.Position.X, Mathf.Round(box.GetCenter().Y), box.Size.X, M.Line), Style.Faint);
        float from = box.Position.X + (float)Repair.ZoneFrom * box.Size.X, to = box.Position.X + (float)Repair.ZoneTo * box.Size.X;
        DrawRect(new Rect2(from, box.Position.Y, to - from, box.Size.Y), _fixed ? ZoneFixed : Zone);
        DrawRect(new Rect2(from, box.Position.Y, M.Line, box.Size.Y), Style.Dim);
        DrawRect(new Rect2(to - M.Line, box.Position.Y, M.Line, box.Size.Y), Style.Dim);
        var mark = new Rect2(box.Position.X + (float)_place * box.Size.X - 0.1f * M.Rem, box.Position.Y, 0.2f * M.Rem, box.Size.Y);
        DrawRect(mark, _holding && !_fixed ? Style.Sig : new Color(Style.Ink, _holding ? 1 : 0.45f));
    }
}
