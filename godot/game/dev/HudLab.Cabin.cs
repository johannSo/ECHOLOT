using Echolot.Core.Game;
using Echolot.Core.Maths;
using Echolot.Game.Entities.Lake;
using Godot;

namespace Echolot.Game.Dev;

/// <summary>The two displays inside the capsule, twice their size, without the capsule.</summary>
public partial class HudLab
{
    private sealed partial class CabinPanel : Control
    {
        private readonly Dive _dive;
        private readonly CabinScreens _screens;

        public CabinPanel(Dive dive)
        {
            _dive = dive;
            _screens = new CabinScreens(this);
            MouseFilter = MouseFilterEnum.Ignore;
        }

        public override void _Process(double delta)
        {
            _screens.Update(delta, _dive);
            QueueRedraw();
        }

        public override void _Draw()
        {
            var size = GetViewportRect().Size;
            var width = (size.X - 60) / 2;
            var height = width * CapsulePages.Height / CapsulePages.Width;
            for (var i = 0; i < CapsulePages.Count; i++)
                if (_screens.Picture(i) is { } picture) DrawTextureRect(picture, new Rect2(20 + i * (width + 20), (size.Y - height) / 2, width, height), false);
        }
    }

    /// <summary>40 m beside the way, 3 m below the ice.</summary>
    private void InTheCapsule()
    {
        var dive = Capsule(2795, 2911);
        dive.Put(new DVec3(70, DiveLayout.RY - 9, -160), 0.7);
        Give(dive, nameof(Dive.Phase), DivePhase.Water);
        Give(dive, nameof(Dive.CeilingDistance), 2.8);
        Give(dive, nameof(Dive.FloorDistance), 113.0);
        g.SetMode("dive");
        _back.AddChild(new CabinPanel(dive));
    }
}
