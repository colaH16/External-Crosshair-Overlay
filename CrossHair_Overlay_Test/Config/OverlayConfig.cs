using System;
using System.Text.RegularExpressions;
using System.Xml.Serialization;

namespace External_Crosshair_Overlay.Config
{
    public enum Reach { Fixed, Game, Monitor }

    public class OverlayConfig
    {
        [XmlAttribute] public string Game { get; set; } = "Default";
        public Reach Reach { get; set; } = Reach.Monitor;
        public int Thickness { get; set; } = 2;
        public int Length { get; set; } = 24;
        public int Gap { get; set; } = 6;
        public int DotSize { get; set; } = 4;
        public bool Outline { get; set; } = true;
        public string Color { get; set; } = "#C020FF";
        public double Opacity { get; set; } = 0.85;
        public string Image { get; set; } = "";
        public double ImageScale { get; set; } = 1;
        public int OffsetX { get; set; }
        public int OffsetY { get; set; }

        public static bool ValidColor(string color) =>
            color != null && Regex.IsMatch(color, @"\A#[0-9A-Fa-f]{6}\z");

        public static int LimitOffset(int n) => Math.Max(-16384, Math.Min(16384, n));

        public void Normalize()
        {
            Thickness = Math.Max(1, Math.Min(24, Thickness));
            Length = Math.Max(1, Math.Min(4096, Length));
            Gap = Math.Max(0, Math.Min(100, Gap));
            DotSize = Math.Max(0, Math.Min(32, DotSize));
            if (!ValidColor(Color)) Color = "#C020FF";
            Opacity = double.IsNaN(Opacity) ? 0.85 : Math.Max(0, Math.Min(1, Opacity));
            ImageScale = double.IsNaN(ImageScale) ? 1 : Math.Max(0.01, Math.Min(5, ImageScale));
            OffsetX = LimitOffset(OffsetX);
            OffsetY = LimitOffset(OffsetY);
        }
    }
}
