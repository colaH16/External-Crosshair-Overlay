using System;
using System.Text.RegularExpressions;
using System.Xml.Serialization;

namespace External_Crosshair_Overlay.Config
{
    public enum DotShape { Square, Circle, Diamond, Ring }
    [Flags]
    public enum SettingSections
    {
        None = 0, Primary = 1, Alternate = 2, Mouse = 4, Keyboard = 8, Offset = 16,
        All = Primary | Alternate | Mouse | Keyboard | Offset
    }

    public enum Reach { Fixed, Game, Monitor }

    public class SightStyle
    {
        public Reach Reach { get; set; } = Reach.Monitor;
        public int Thickness { get; set; } = 2;
        public int Length { get; set; } = 24;
        public int Gap { get; set; } = 6;
        public int DotSize { get; set; } = 4;
        public bool ShowDot { get; set; } = true;
        public DotShape Shape { get; set; }
        public int RingThickness { get; set; } = 1;
        public bool? DotAntialias { get; set; }
        public bool ShouldSerializeDotAntialias() => DotAntialias.HasValue;
        [XmlIgnore] public bool EffectiveAA => DotAntialias ?? (Shape != DotShape.Square);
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
        // AC-011. XML can supply old and new fields in either order. Only missing
        // channels use the legacy value; a stored zero is a real choice.
        const double DefaultOpacity = 0.85;
        double legacy = DefaultOpacity;
        double? lineAlpha, edgeAlpha, dotAlpha, rimAlpha, imageAlpha;
        static double Clamp(double value) =>
            double.IsNaN(value) ? DefaultOpacity : Math.Max(0, Math.Min(1, value));

        [XmlElement("Opacity")]
        public double LegacyOpacity { get => legacy; set => legacy = Clamp(value); }
        public bool ShouldSerializeLegacyOpacity() => false;
        public double LineOpacity { get => lineAlpha ?? legacy; set => lineAlpha = Clamp(value); }
        public double LineOutlineOpacity { get => edgeAlpha ?? legacy; set => edgeAlpha = Clamp(value); }
        public double DotOpacity { get => dotAlpha ?? legacy; set => dotAlpha = Clamp(value); }
        public double DotOutlineOpacity { get => rimAlpha ?? legacy; set => rimAlpha = Clamp(value); }
        // AC-011/035/040. Compatibility data belongs to this preset alone.
        // Preserve even out-of-range XML values without using them to draw or copy a style.
        public double ImageOpacity { get => imageAlpha ?? legacy; set => imageAlpha = value; }
        public string Image { get; set; } = "";
        public double ImageScale { get; set; } = 1;
        internal bool HasImageSettings => !string.IsNullOrEmpty(Image) ||
            ImageScale != 1 || ImageOpacity != DefaultOpacity;

        public SightStyle Copy()
        {
            var copy = new SightStyle();
            copy.CopyFrom(this);
            return copy;
        }

        public void CopyFrom(SightStyle source)
        {
            Reach = source.Reach;
            Thickness = source.Thickness;
            Length = source.Length;
            Gap = source.Gap;
            DotSize = source.DotSize;
            ShowDot = source.ShowDot;
            Shape = source.Shape;
            DotAntialias = source.DotAntialias;
            RingThickness = source.RingThickness;
            ShowLeftArm = source.ShowLeftArm;
            ShowRightArm = source.ShowRightArm;
            ShowTopArm = source.ShowTopArm;
            ShowBottomArm = source.ShowBottomArm;
            ShowLineOutline = source.ShowLineOutline;
            ShowDotOutline = source.ShowDotOutline;
            OutlineThickness = source.OutlineThickness;
            DotOutlineThickness = source.DotOutlineThickness;
            OutlineColor = source.OutlineColor;
            DotOutlineColor = source.DotOutlineColor;
            DotColor = source.DotColor;
            Color = source.Color;
            LinkDotColors = source.LinkDotColors;
            LineOpacity = source.LineOpacity;
            LineOutlineOpacity = source.LineOutlineOpacity;
            DotOpacity = source.DotOpacity;
            DotOutlineOpacity = source.DotOutlineOpacity;
        }

        // AC-049. Compares exactly the data CopyFrom copies, including values the current shape or
        // link hides. Image settings and profile-only state are not part of the appearance.
        public bool HasSameAppearance(SightStyle other)
        {
            if (other == null) return false;
            return Reach == other.Reach &&
                Thickness == other.Thickness &&
                Length == other.Length &&
                Gap == other.Gap &&
                DotSize == other.DotSize &&
                ShowDot == other.ShowDot &&
                Shape == other.Shape &&
                DotAntialias == other.DotAntialias &&
                RingThickness == other.RingThickness &&
                ShowLeftArm == other.ShowLeftArm &&
                ShowRightArm == other.ShowRightArm &&
                ShowTopArm == other.ShowTopArm &&
                ShowBottomArm == other.ShowBottomArm &&
                ShowLineOutline == other.ShowLineOutline &&
                ShowDotOutline == other.ShowDotOutline &&
                OutlineThickness == other.OutlineThickness &&
                DotOutlineThickness == other.DotOutlineThickness &&
                SameColor(OutlineColor, other.OutlineColor) &&
                SameColor(DotOutlineColor, other.DotOutlineColor) &&
                SameColor(DotColor, other.DotColor) &&
                SameColor(Color, other.Color) &&
                LinkDotColors == other.LinkDotColors &&
                LineOpacity == other.LineOpacity &&
                LineOutlineOpacity == other.LineOutlineOpacity &&
                DotOpacity == other.DotOpacity &&
                DotOutlineOpacity == other.DotOutlineOpacity;
        }

        static bool SameColor(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        public static bool ValidColor(string color) =>
            color != null && Regex.IsMatch(color, @"\A#[0-9A-Fa-f]{6}\z");

        public static int LimitOffset(int n) => Math.Max(-16384, Math.Min(16384, n));

        public virtual void Normalize()
        {
            Thickness = Math.Max(1, Math.Min(24, Thickness));
            Length = Math.Max(1, Math.Min(4096, Length));
            Gap = Math.Max(0, Math.Min(100, Gap));
            RingThickness = Math.Max(1, Math.Min(16, RingThickness));
            DotSize = Math.Max(0, Math.Min(32, DotSize));
            if (!ValidColor(Color)) Color = "#C020FF";
            // Resolve the legacy fallback before the line color can change.
            DotColor = ValidColor(DotColor) ? DotColor : Color;
            if (!ValidColor(OutlineColor)) OutlineColor = "#000000";
            if (!ValidColor(DotOutlineColor)) DotOutlineColor = "#000000";
            OutlineThickness = Math.Max(0, Math.Min(MaxOutline, OutlineThickness));
            DotOutlineThickness = Math.Max(0, Math.Min(MaxOutline, DotOutlineThickness));
        }
    }

    // Keep the primary style at the XML root for profiles written before dual presets.
    public class OverlayConfig : SightStyle
    {
        [XmlAttribute] public string Game { get; set; } = "Default";
        public int OffsetX { get; set; }
        public int OffsetY { get; set; }
        // A saved action wins over the legacy flag in either XML element order.
        InputAction? rightAction;
        bool legacyRight = true;
        [XmlElement("HideOnRightClick")]
        public bool LegacyRight
        {
            get => HideOnRightClick;
            set => legacyRight = value;
        }
        [XmlIgnore] public bool HideOnRightClick
        {
            get => RightAction == InputAction.HoldHide;
            set => RightAction = value ? InputAction.HoldHide : InputAction.None;
        }
        public InputAction LeftAction { get; set; }
        public InputAction RightAction
        {
            get => rightAction ?? (legacyRight ? InputAction.HoldHide : InputAction.None);
            set => rightAction = value;
        }
        public InputAction MiddleAction { get; set; }
        public InputAction X1Action { get; set; } = InputAction.HoldHide;
        public InputAction X2Action { get; set; } = InputAction.HoldHide;

        // Index order matches MouseAction. Missing entries in older profiles are immediate.
        public const int MaxDelayMs = 1000;
        public int[] AlternateDelayMs { get; set; } = new int[5];

        public int DelayMs(int index)
        {
            if (index < 0 || index >= 5) throw new ArgumentOutOfRangeException(nameof(index));
            return AlternateDelayMs == null || index >= AlternateDelayMs.Length
                ? 0 : Math.Max(0, Math.Min(MaxDelayMs, AlternateDelayMs[index]));
        }

        public InputAction MouseAction(int index)
        {
            switch (index)
            {
                case 0: return LeftAction;
                case 1: return RightAction;
                case 2: return MiddleAction;
                case 3: return X1Action;
                case 4: return X2Action;
                default: throw new ArgumentOutOfRangeException(nameof(index));
            }
        }

        public void SetMouseAction(int index, InputAction action)
        {
            switch (index)
            {
                case 0: LeftAction = action; break;
                case 1: RightAction = action; break;
                case 2: MiddleAction = action; break;
                case 3: X1Action = action; break;
                case 4: X2Action = action; break;
                default: throw new ArgumentOutOfRangeException(nameof(index));
            }
        }
        public Shortcut[] Shortcuts { get; set; } = Shortcut.Defaults();
        public bool HideWhenUnfocused { get; set; }
        public bool UseAlternate { get; set; }
        public SightStyle Alternate { get; set; }

        // AC-022/040. A reset may keep an Alternate solely to round-trip its image fields.
        // Older disabled presets have no marker and remain fully initialized.
        public bool AlternateDormant { get; set; }
        public bool ShouldSerializeAlternateDormant() => AlternateDormant && Alternate != null;
        [XmlIgnore] public bool HasAlternateStyle => Alternate != null && !AlternateDormant;

        void SetAlternateStyle(SightStyle source)
        {
            if (Alternate == null) Alternate = new SightStyle();
            Alternate.CopyFrom(source);
            AlternateDormant = false;
        }

        public void ResetAllStyles()
        {
            var defaults = new SightStyle();
            CopyFrom(defaults);
            UseAlternate = false;
            AlternateDormant = Alternate != null && Alternate.HasImageSettings;
            if (AlternateDormant) Alternate.CopyFrom(defaults);
            else Alternate = null;
        }

        // AC-035. The destination owns all mutable data and retains its identity.
        public void ImportSettings(OverlayConfig source, SettingSections sections)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if ((sections & ~SettingSections.All) != 0) throw new ArgumentOutOfRangeException(nameof(sections));
            if ((sections & SettingSections.Primary) != 0) CopyFrom(source);
            if ((sections & SettingSections.Alternate) != 0 && source.HasAlternateStyle)
            {
                SetAlternateStyle(source.Alternate);
                UseAlternate = source.UseAlternate;
            }
            if ((sections & SettingSections.Mouse) != 0)
            {
                var delays = new int[5];
                for (int i = 0; i < delays.Length; i++)
                {
                    SetMouseAction(i, source.MouseAction(i));
                    delays[i] = source.DelayMs(i);
                }
                AlternateDelayMs = delays;
            }
            if ((sections & SettingSections.Keyboard) != 0)
                Shortcuts = source.Shortcuts == null ? null : Array.ConvertAll(source.Shortcuts,
                    key => key == null ? null : new Shortcut(key.Key, key.Action, key.Modifiers));
            if ((sections & SettingSections.Offset) != 0)
            {
                OffsetX = source.OffsetX;
                OffsetY = source.OffsetY;
            }
        }

        public void ResetInputSettings()
        {
            var defaults = new OverlayConfig();
            ImportSettings(defaults, SettingSections.Mouse | SettingSections.Keyboard);
            HideWhenUnfocused = defaults.HideWhenUnfocused;
        }

        public void EnableAlternate()
        {
            if (!HasAlternateStyle) SetAlternateStyle(this);
            UseAlternate = true;
        }

        public SightStyle Style(bool alternate)
        {
            return alternate && UseAlternate && HasAlternateStyle ? Alternate : this;
        }

        public override void Normalize()
        {
            base.Normalize();
            var delays = new int[5];
            for (int i = 0; i < delays.Length; i++) delays[i] = DelayMs(i);
            AlternateDelayMs = delays;
            if (UseAlternate) EnableAlternate();
            Alternate?.Normalize();
            OffsetX = LimitOffset(OffsetX);
            OffsetY = LimitOffset(OffsetY);
        }
    }
}
