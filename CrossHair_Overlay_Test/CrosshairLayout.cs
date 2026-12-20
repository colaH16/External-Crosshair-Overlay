using System;
using System.Collections.Generic;
using External_Crosshair_Overlay.Config;

namespace External_Crosshair_Overlay
{
    // Integer device pixels. Even widths straddle the central pixel boundary on even screens.
    public struct Box
    {
        public readonly int X, Y, Width, Height;
        public readonly bool IsDot;
        public Box(int x, int y, int w, int h, bool isDot = false)
        {
            X = x; Y = y; Width = w; Height = h; IsDot = isDot;
        }
    }

    public static class CrosshairLayout
    {
        public static IEnumerable<Box> Parts(OverlayConfig c, int width, int height, int cx, int cy)
        {
            int t = c.Thickness, dot = c.DotSize;
            int x = cx - t / 2, y = cy - t / 2;
            int left = cx - dot / 2 - c.Gap, top = cy - dot / 2 - c.Gap;
            int right = cx - dot / 2 + dot + c.Gap, bottom = cy - dot / 2 + dot + c.Gap;
            bool fixedSize = c.Reach == Reach.Fixed;
            int l = fixedSize ? c.Length : Math.Max(0, left);
            int r = fixedSize ? c.Length : Math.Max(0, width - right);
            int u = fixedSize ? c.Length : Math.Max(0, top);
            int d = fixedSize ? c.Length : Math.Max(0, height - bottom);
            if (c.ShowLeftArm && l > 0) yield return new Box(left - l, y, l, t);
            if (c.ShowRightArm && r > 0) yield return new Box(right, y, r, t);
            if (c.ShowTopArm && u > 0) yield return new Box(x, top - u, t, u);
            if (c.ShowBottomArm && d > 0) yield return new Box(x, bottom, t, d);
            if (dot > 0) yield return new Box(cx - dot / 2, cy - dot / 2, dot, dot, isDot: true);
        }
    }

    public sealed class InputState
    {
        // RAWMOUSE.usButtonFlags: right, X1 and X2 each have separate down/up bits.
        const int Right = 0x0004, Sides = 0x0040 | 0x0100;
        int held;
        public bool HideOnRightClick { get; set; } = true;
        public bool Disabled { get; private set; }
        // Track even ignored presses so the checkbox takes effect mid-hold.
        public bool Visible => !Disabled && (held & Sides) == 0 &&
            (!HideOnRightClick || (held & Right) == 0);
        public void Toggle() { Disabled = !Disabled; }
        public void Buttons(int flags)
        {
            const int down = Right | Sides;
            held |= flags & down;
            held &= ~((flags >> 1) & down);
        }
    }
}
