using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using External_Crosshair_Overlay.Config;

namespace External_Crosshair_Overlay
{
    public partial class ECO_MainGUI
    {
        static readonly string[] MouseNames = { "왼쪽", "오른쪽", "휠 클릭", "마우스 4", "마우스 5" };
        static readonly string[] ActionNames = {
            "사용 안 함", "누르는 동안 숨기기", "표시 / 숨김 전환", "누르는 동안 보조 사용", "기본 / 보조 전환",
            "위치 조정 모드", "왼쪽 1px", "오른쪽 1px", "위 1px", "아래 1px",
            "왼쪽 10px", "오른쪽 10px", "위 10px", "아래 10px"
        };
        readonly ComboBox[] mouseMenus = new ComboBox[5];
        readonly TextBox[] delayFields = new TextBox[5];

        readonly int[] originalDelay = new int[5];

        void ShowDelay(int index)
        {
            var field = delayFields[index];
            var action = config.MouseAction(index);
            ((StackPanel)field.Parent).Visibility = config.UseAlternate && InputState.NeedsAlternate(action)
                ? Visibility.Visible : Visibility.Collapsed;
            originalDelay[index] = config.DelayMs(index);
            field.Text = originalDelay[index].ToString();
            field.Foreground = System.Windows.Media.Brushes.Black;
        }

        void EditDelay(object sender, TextChangedEventArgs e)
        {
            if (loading) return;
            var field = (TextBox)sender;
            int index = (int)field.Tag;
            int value;
            bool valid = int.TryParse(field.Text, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out value) && value <= OverlayConfig.MaxDelayMs;
            field.Foreground = valid ? System.Windows.Media.Brushes.Black : System.Windows.Media.Brushes.Firebrick;
            if (!valid)
            {
                // Discard the entire invalid edit, including any valid numeric prefix.
                config.AlternateDelayMs[index] = originalDelay[index];
                Status.Text = $"0~1000 사이 정수만 적용됩니다. 이전 값 {originalDelay[index]} ms를 유지합니다.";
                return;
            }
            if (value == config.DelayMs(index))
            {
                if (field.IsKeyboardFocused) Status.Text = $"보조 진입 지연 {value} ms";
                return;
            }
            config.AlternateDelayMs[index] = value;
            Status.Text = "보조 진입 지연 변경  ·  다음 누름부터 적용됩니다.";
        }

        void CreateMouseRows()
        {
            for (int i = 0; i < mouseMenus.Length; ++i)
            {
                var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                row.Children.Add(new TextBlock { Text = MouseNames[i], Width = 115 });
                var box = new ComboBox { Tag = i };
                System.Windows.Automation.AutomationProperties.SetName(box, MouseNames[i]);
                box.SelectionChanged += MouseChoice;
                mouseMenus[i] = box;
                var delay = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 0, 0) };
                DockPanel.SetDock(delay, Dock.Right);
                delay.Children.Add(new TextBlock { Text = "진입 지연" });
                var field = new TextBox { Tag = i, Width = 52, MaxLength = 4, Padding = new Thickness(3),
                    VerticalContentAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right,
                    Margin = new Thickness(6, 0, 4, 0), ToolTip = "0~1000 ms · 0은 즉시 전환" };
                System.Windows.Automation.AutomationProperties.SetName(field, MouseNames[i] + " 보조 진입 지연 (ms)");
                field.GotKeyboardFocus += (s, e) => originalDelay[(int)field.Tag] = config.DelayMs((int)field.Tag);
                field.TextChanged += EditDelay;
                field.LostKeyboardFocus += (s, e) => ShowDelay((int)field.Tag);
                delayFields[i] = field;
                delay.Children.Add(field);
                delay.Children.Add(new TextBlock { Text = "ms" });
                row.Children.Add(delay);
                row.Children.Add(box);
                MouseRows.Children.Add(row);
            }
        }

        void LoadMouseRows()
        {
            MouseTip.Text = config.UseAlternate
                ? "보조 진입만 0~1000 ms 늦출 수 있습니다. 대기 중 홀드를 놓거나 전환을 다시 누르면 취소됩니다. 복귀와 숨김은 즉시 적용됩니다."
                : "모양 탭에서 보조 프리셋을 켜면 보조 사용과 전환을 지정할 수 있습니다.";
            for (int i = 0; i < mouseMenus.Length; ++i)
            {
                var box = mouseMenus[i];
                box.Items.Clear();
                for (int j = 0; j < (config.UseAlternate ? 5 : 3); ++j) box.Items.Add(ActionNames[j]);
                int selected = (int)config.MouseAction(i);
                box.SelectedIndex = selected < box.Items.Count ? selected : 0;
                ShowDelay(i);
            }
        }

        void MouseChoice(object sender, SelectionChangedEventArgs e)
        {
            var box = (ComboBox)sender;
            if (loading || box.SelectedIndex < 0) return;
            int index = (int)box.Tag;
            if (EditingOutput) state.CancelEntry(index);
            testing?.CancelEntry(index);
            config.SetMouseAction(index, (InputAction)box.SelectedIndex);
            ShowDelay(index);
            ScheduleEntry();
            Apply();
        }
    }
}
