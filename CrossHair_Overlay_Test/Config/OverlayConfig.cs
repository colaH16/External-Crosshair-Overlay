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
        public bool ShowLeftArm { get; set; } = true;
        public bool ShowRightArm { get; set; } = true;
        public bool ShowTopArm { get; set; } = true;
        public bool ShowBottomArm { get; set; } = true;
        public bool ShowLineOutline { get; set; } = true;
        public bool ShowDotOutline { get; set; } = true;
        // Old .conf files stored one switch for both 1 px black outlines.
        [XmlElement("Outline")]
        public bool LegacyOutline
        {
            get => OutlineThickness > 0 || DotOutlineThickness > 0;
            set => OutlineThickness = DotOutlineThickness = value ? 1 : 0;
        }
        public bool ShouldSerializeLegacyOutline() => false;

        public const int MaxOutline = 12;
        public int OutlineThickness { get; set; } = 1;
        public int DotOutlineThickness { get; set; } = 1;
        public string OutlineColor { get; set; } = "#000000";
        public string DotOutlineColor { get; set; } = "#000000";
        // A missing dot color inherits the original profile's color at load time.
        string dotColor;
        public string DotColor { get => dotColor ?? Color; set => dotColor = value; }
        public string Color { get; set; } = "#C020FF";
        // Persist the original dot pair even while the editor and renderer follow the arms.
        public bool LinkDotColors { get; set; }
        [XmlIgnore] public string EffectiveDotColor => LinkDotColors ? Color : DotColor;
        [XmlIgnore] public string EffectiveDotOutlineColor => LinkDotColors ? OutlineColor : DotOutlineColor;
        public bool HideOnRightClick { get; set; } = true;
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
            // Resolve the legacy fallback before the line color can change.
            DotColor = ValidColor(DotColor) ? DotColor : Color;
            if (!ValidColor(OutlineColor)) OutlineColor = "#000000";
            if (!ValidColor(DotOutlineColor)) DotOutlineColor = "#000000";
            OutlineThickness = Math.Max(0, Math.Min(MaxOutline, OutlineThickness));
            DotOutlineThickness = Math.Max(0, Math.Min(MaxOutline, DotOutlineThickness));
            Opacity = double.IsNaN(Opacity) ? 0.85 : Math.Max(0, Math.Min(1, Opacity));
            ImageScale = double.IsNaN(ImageScale) ? 1 : Math.Max(0.01, Math.Min(5, ImageScale));
            OffsetX = LimitOffset(OffsetX);
            OffsetY = LimitOffset(OffsetY);
        }
    }
}
