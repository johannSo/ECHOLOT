using Echolot.Core;
using Echolot.Game.Dev;
using Echolot.Game.Ui;
using Godot;

namespace Echolot.Game.Checks;

/// <summary>The interface in a window of any size, without a 3D picture; works without a display, too.</summary>
internal sealed class UiBench
{
    private readonly SubViewport _window;
    private readonly Node _root;

    public UiBench(Node root, int width, int height)
    {
        _root = root;
        _window = new SubViewport { Size = new Vector2I(width, height), RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled };
        Lab = new HudLab { Driven = true };
        root.AddChild(_window);
        _window.AddChild(Lab);
    }

    public HudLab Lab { get; }
    public GameUi Ui => Lab.Interface;
    public Vector2 Size => _window.Size;

    public void Close() => _window.QueueFree();

    public void Frames(int count, double seconds = 1 / 30.0)
    {
        for (var i = 0; i < count; i++) Lab.Frame(seconds);
    }

    /// <summary>A text on the screen. Owner: what it was drawn by.</summary>
    public readonly record struct Seen(CanvasItem Owner, Rect2 Box, string Text);

    /// <summary>Has everything drawn once and returns the texts that are visible, with their place in the window.</summary>
    public async Task<List<Seen>> Look()
    {
        var all = new List<Seen>();
        Pen.Audit = (item, box, text) => all.Add(new Seen(item, box, text));
        try
        {
            Redraw(_window);
            await _root.ToSignal(_root.GetTree(), SceneTree.SignalName.ProcessFrame);
            await _root.ToSignal(_root.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        finally
        {
            Pen.Audit = null;
        }
        var visible = new List<Seen>();
        foreach (var seen in all)
        {
            if (!GodotObject.IsInstanceValid(seen.Owner) || seen.Owner.IsQueuedForDeletion() || !Shown(seen.Owner)) continue;
            visible.Add(seen with { Box = seen.Owner.GetGlobalTransformWithCanvas() * seen.Box });
        }
        return visible;
    }

    private static void Redraw(Node node)
    {
        if (node is CanvasItem item) item.QueueRedraw();
        foreach (var child in node.GetChildren()) Redraw(child);
    }

    /// <summary>Visible, and not in the middle of fading out.</summary>
    private static bool Shown(CanvasItem item)
    {
        var alpha = 1f;
        for (Node? node = item; node is not null; node = node.GetParent())
        {
            if (node.IsQueuedForDeletion()) return false;
            if (node is CanvasLayer { Visible: false }) return false;
            if (node is not CanvasItem c) continue;
            if (!c.Visible) return false;
            alpha *= c.Modulate.A;
        }
        return alpha > 0.05f;
    }

    /// <summary>The scrolled part something lies in, or null.</summary>
    public static ScrollArea? AreaOf(CanvasItem item)
    {
        for (Node? node = item; node is not null; node = node.GetParent()) if (node is ScrollArea area) return area;
        return null;
    }

    /// <summary>The credits move through the window from below.</summary>
    private static bool Rolls(CanvasItem item) => item is Block && item.GetParent()?.GetParent() is RollScreen;

    /// <summary>What does not fit: beyond the window, outside its button, or over another text.</summary>
    public List<string> Problems(List<Seen> texts)
    {
        var bad = new List<string>();
        var window = new Rect2(Vector2.Zero, Size);
        var plain = new List<(Seen Seen, Rect2 Box)>();
        foreach (var t in texts)
        {
            if (Rolls(t.Owner))
            {
                if (t.Box.Position.X < 0 || t.Box.End.X > Size.X) bad.Add($"\"{t.Text}\" is wider than the window");
                continue;
            }
            var area = AreaOf(t.Owner);
            var room = window;
            if (area is not null)
            {
                var part = area.GetGlobalRect();
                // Above and below one can get by scrolling, but to the side everything has to fit; the end can be reached.
                room = new Rect2(part.Position.X, part.Position.Y - area.At, part.Size.X, part.Size.Y + area.Range);
            }
            if (!room.Grow(1).Encloses(t.Box) && t.Owner is not (MapCanvas or MarkerNode)) bad.Add($"\"{t.Text}\" at {t.Box} is outside {room} ({t.Owner.GetType().Name})");
            if (t.Owner is UiButton button && !button.GetGlobalRect().Grow(1).Encloses(t.Box)) bad.Add($"\"{t.Text}\" does not fit into its button");
            // Names on the map and at the markers have their own rules; they may lie anywhere.
            if (t.Owner is MapCanvas or MarkerNode) continue;
            var box = area is null ? t.Box : t.Box.Intersection(area.GetGlobalRect());
            if (box.Size.Y < 0.5f * t.Box.Size.Y) continue;
            foreach (var (other, otherBox) in plain)
            {
                var both = box.Intersection(otherBox);
                if (both.Size.X > 1.5f && both.Size.Y > 0.12f * Math.Min(box.Size.Y, otherBox.Size.Y) && !(other.Owner == t.Owner && other.Text == t.Text)) bad.Add($"\"{t.Text}\" lies over \"{other.Text}\" ({t.Owner.GetType().Name}, {other.Owner.GetType().Name})");
            }
            plain.Add((t, box));
        }
        return bad;
    }
}
