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
                row.Children.Add(box);
                MouseRows.Children.Add(row);
            }
        }

        void LoadMouseRows()
        {
            MouseTip.Text = config.UseAlternate
                ? "누르는 동안은 버튼을 놓으면 복귀합니다. 창으로 돌아오면 전환은 초기화되고 홀드는 현재 버튼을 따릅니다."
                : "모양 탭에서 보조 프리셋을 켜면 보조 사용과 전환을 지정할 수 있습니다.";
            for (int i = 0; i < mouseMenus.Length; ++i)
            {
                var box = mouseMenus[i];
                box.Items.Clear();
                for (int j = 0; j < (config.UseAlternate ? 5 : 3); ++j) box.Items.Add(ActionNames[j]);
                int selected = (int)config.MouseAction(i);
                box.SelectedIndex = selected < box.Items.Count ? selected : 0;
            }
        }

        void MouseChoice(object sender, SelectionChangedEventArgs e)
        {
            var box = (ComboBox)sender;
            if (loading || box.SelectedIndex < 0) return;
            config.SetMouseAction((int)box.Tag, (InputAction)box.SelectedIndex);
            Apply();
        }
    }
}
