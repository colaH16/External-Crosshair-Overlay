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
        // Sample coordinates relative to the center of the dot, in device pixels.
        public enum Ink { Arms, Hole, Fill, Rim }

        public static Ink DotSample(SightStyle style, double x, double y, int edge)
        {
            double radius = style.DotSize * 0.5;
            if (style.Shape == DotShape.Diamond)
            {
                double d = Math.Abs(x) + Math.Abs(y);
                return d <= radius ? Ink.Fill : d <= radius + edge ? Ink.Rim : Ink.Arms;
            }
            double squared = x * x + y * y;
            if (squared > radius * radius)
                return squared <= (radius + edge) * (radius + edge) ? Ink.Rim : Ink.Arms;
            if (style.Shape == DotShape.Ring)
            {
                // Keep the requested thickness in the profile even on smaller dots.
                double inner = radius - Math.Min(style.RingThickness, Math.Max(1, (style.DotSize - 1) / 2));
                if (inner > 0 && squared < inner * inner) return Ink.Hole;
            }
            return Ink.Fill;
        }

        public static IEnumerable<Box> Parts(SightStyle c, int width, int height, int cx, int cy)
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
            if (dot > 0 && c.ShowDot) yield return new Box(cx - dot / 2, cy - dot / 2, dot, dot, isDot: true);
        }
    }

}
