using External_Crosshair_Overlay.Config;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace External_Crosshair_Overlay
{
    public partial class ColorField : UserControl
    {
        static readonly Dictionary<string, string> palette = new Dictionary<string, string> {
            { "바이올렛", "#C020FF" }, { "마젠타", "#FF00B8" }, { "시안", "#00DEFF" },
            { "화이트", "#FFFFFF" }, { "블랙", "#000000" }, { "레드", "#FF0000" },
            { "블루", "#0000FF" }, { "아쿠아", "#00FFFF" }, { "연보라", "#EE82EE" },
            { "브라운", "#A52A2A" }, { "슬레이트", "#708090" }, { "초콜릿", "#D2691E" },
            { "크림슨", "#DC143C" }, { "연두", "#90EE90" }, { "적갈색", "#800000" },
            { "옐로 그린", "#9ACD32" }
        };

        public event RoutedEventHandler ValueChanged;
        public string Value { get => Hex.Text; set => Hex.Text = value; }
        public bool Valid => OverlayConfig.ValidColor(Value);

        public ColorField()
        {
            InitializeComponent();
            Colors.ItemsSource = palette;
        }

        void ChooseColor(object sender, SelectionChangedEventArgs e)
        {
            if (Colors.SelectedIndex < 0) return;
            string selected = ((KeyValuePair<string, string>)Colors.SelectedItem).Value;
            if (!string.Equals(Value, selected, StringComparison.OrdinalIgnoreCase)) Value = selected;
        }

        void HexChanged(object sender, TextChangedEventArgs e)
        {
            Colors.SelectedIndex = palette.Values.ToList().FindIndex(
                color => string.Equals(Value, color, StringComparison.OrdinalIgnoreCase));
            Swatch.Background = Valid ? new SolidColorBrush((Color)ColorConverter.ConvertFromString(Value))
                                      : Brushes.Transparent;
            Hex.Background = Valid ? Brushes.White : Brushes.MistyRose;
            ValueChanged?.Invoke(this, new RoutedEventArgs());
        }
    }
}
