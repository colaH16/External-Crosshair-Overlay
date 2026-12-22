using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using External_Crosshair_Overlay.Config;
using static External_Crosshair_Overlay.ECO_MainGUI;

namespace External_Crosshair_Overlay
{
    internal static class ProfileChanges
    {
        const string None = "없음";
        const string SameAsPrimary = "기본과 동일";

        // 변경이 없으면 빈 문자열. null 모델의 값은 "없음"으로 표시한다.
        public static string Describe(OverlayConfig before, OverlayConfig after)
        {
            var lines = new List<string>();
            if (ReferenceEquals(before, after)) return "";

            void Row(string name, Func<OverlayConfig, string> get) =>
                Add(lines, name, before == null ? None : get(before), after == null ? None : get(after));

            AddStyle(lines, "", before, after);
            Row("보조 십자선 사용", c => OnOff(c.UseAlternate));
            AddAlternate(lines, before, after);

            Row("가로 위치", c => Px(c.OffsetX));
            Row("세로 위치", c => Px(c.OffsetY));

            for (int i = 0; i < MouseNames.Length; i++)
            {
                int index = i;
                Row(MouseNames[i] + " 동작", c => ActionName((int)c.MouseAction(index)));
                Row(MouseNames[i] + " 보조 진입 지연", c => Number(c.DelayMs(index)) + " ms");
            }

            Shortcut[] oldKeys = Bindings(before), newKeys = Bindings(after);
            for (int i = 1; i < ActionNames.Length; i++)
                Add(lines, "단축키 · " + ActionNames[i], Chords(oldKeys, i), Chords(newKeys, i));

            Row("게임 창 비활성 시 숨기기", c => OnOff(c.HideWhenUnfocused));
            return string.Join(Environment.NewLine, lines);
        }

        static void Add(List<string> lines, string name, string before, string after)
        {
            if (before != after) lines.Add($"{name}   {before} → {after}");
        }

        static void AddAlternate(List<string> lines, OverlayConfig before, OverlayConfig after)
        {
            SightStyle a = AlternateOf(before), b = AlternateOf(after);
            if ((a == null) != (b == null))
            {
                // 기본값을 복사해 만든 보조 설정은 전체 항목 대신 한 줄로 요약한다.
                var differences = new List<string>();
                AddStyle(differences, "", a == null ? after : before, a ?? b);
                if (differences.Count == 0)
                {
                    Add(lines, "보조 십자선 설정", a == null ? None : SameAsPrimary, b == null ? None : SameAsPrimary);
                    return;
                }
            }
            AddStyle(lines, "보조 · ", a, b);
        }

        static SightStyle AlternateOf(OverlayConfig c) => c != null && c.HasAlternateStyle ? c.Alternate : null;

        static void AddStyle(List<string> lines, string prefix, SightStyle before, SightStyle after)
        {
            void Row(string name, Func<SightStyle, string> get) =>
                Add(lines, prefix + name, before == null ? None : get(before), after == null ? None : get(after));

            Row("십자선 길이 방식", s => ReachName(s.Reach));
            Row("십자선 길이", s => Px(s.Length));
            Row("십자선 두께", s => Px(s.Thickness));
            Row("십자선 중앙 간격", s => Px(s.Gap));
            Row("십자선 색상", s => Hex(s.Color));
            Row("십자선 불투명도", s => Percent(s.LineOpacity));
            Row("왼쪽 선 표시", s => OnOff(s.ShowLeftArm));
            Row("오른쪽 선 표시", s => OnOff(s.ShowRightArm));
            Row("위쪽 선 표시", s => OnOff(s.ShowTopArm));
            Row("아래쪽 선 표시", s => OnOff(s.ShowBottomArm));
            Row("십자선 외곽선 표시", s => OnOff(s.ShowLineOutline));
            Row("십자선 외곽선 두께", s => Px(s.OutlineThickness));
            Row("십자선 외곽선 색상", s => Hex(s.OutlineColor));
            Row("십자선 외곽선 불투명도", s => Percent(s.LineOutlineOpacity));

            Row("중앙 점 표시", s => OnOff(s.ShowDot));
            Row("중앙 점 모양", s => ShapeName(s.Shape));
            Row("중앙 점 크기", s => Px(s.DotSize));
            Row("중앙 점 링 두께", s => Px(s.RingThickness));
            Row("중앙 점 안티앨리어싱", s => s.DotAntialias.HasValue ? OnOff(s.DotAntialias.Value) : "자동");
            Row("중앙 점 색상을 십자선과 연동", s => OnOff(s.LinkDotColors));
            Row("중앙 점 색상", s => Hex(s.DotColor));
            Row("중앙 점 불투명도", s => Percent(s.DotOpacity));
            Row("중앙 점 외곽선 표시", s => OnOff(s.ShowDotOutline));
            Row("중앙 점 외곽선 두께", s => Px(s.DotOutlineThickness));
            Row("중앙 점 외곽선 색상", s => Hex(s.DotOutlineColor));
            Row("중앙 점 외곽선 불투명도", s => Percent(s.DotOutlineOpacity));
        }

        static string Number(int n) => n.ToString(CultureInfo.InvariantCulture);
        static string Px(int n) => Number(n) + " px";
        static string Percent(double n) => (n * 100).ToString("0.##", CultureInfo.InvariantCulture) + "%";
        static string OnOff(bool on) => on ? "켜짐" : "꺼짐";
        static string Hex(string color) => string.IsNullOrEmpty(color) ? None : color.ToUpperInvariant();
        static string Unknown(int n) => $"알 수 없음 ({Number(n)})";

        static string ActionName(int action) =>
            action >= 0 && action < ActionNames.Length ? ActionNames[action] : Unknown(action);

        static string ReachName(Reach reach)
        {
            switch (reach)
            {
                case Reach.Fixed: return "고정 길이";
                case Reach.Game: return "게임 창 끝까지";
                case Reach.Monitor: return "모니터 끝까지";
                default: return Unknown((int)reach);
            }
        }

        static string ShapeName(DotShape shape)
        {
            switch (shape)
            {
                case DotShape.Square: return "사각형";
                case DotShape.Circle: return "원";
                case DotShape.Diamond: return "마름모";
                case DotShape.Ring: return "링";
                default: return Unknown((int)shape);
            }
        }

        // 실제 적용 규칙(null은 기본값, 잘못된 항목 제외, 중복은 첫 항목 우선)으로 정리한 복사본.
        static Shortcut[] Bindings(OverlayConfig c) =>
            c == null ? new Shortcut[0] : new ShortcutBindings(c.Shortcuts).ToArray();

        static string Chords(Shortcut[] keys, int action)
        {
            string text = string.Join(", ", keys.Where(k => (int)k.Action == action)
                .Select(k => ShortcutEditor.Label(k.Key, k.Modifiers)));
            return text.Length == 0 ? None : text;
        }
    }
}
