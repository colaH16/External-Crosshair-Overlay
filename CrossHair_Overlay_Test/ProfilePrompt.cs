using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace External_Crosshair_Overlay
{
    internal sealed class ProfilePrompt : Window
    {
        public MessageBoxResult Choice { get; private set; } = MessageBoxResult.Cancel;

        readonly bool highContrast = SystemParameters.HighContrast;
        readonly Brush accent, danger, outline;

        public ProfilePrompt(string title, string question, string game, string applied, string saving,
            string impact, string differences, string accept, string discard, string cancel,
            bool common, bool mismatch, bool invalid)
        {
            Title = title;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            UseLayoutRounding = true;
            SizeToContent = SizeToContent.Height;
            Width = Math.Min(552, SystemParameters.WorkArea.Width * 0.95);
            MaxHeight = SystemParameters.WorkArea.Height * 0.92;
            FontFamily = new FontFamily("Segoe UI");
            FontSize = 14;
            Background = highContrast ? SystemColors.WindowBrush : Brushes.White;
            Foreground = highContrast ? SystemColors.WindowTextBrush : ColorBrush("#18233B");
            Brush secondary = highContrast ? Foreground : ColorBrush("#45516A");
            Brush shared = highContrast ? Foreground : ColorBrush("#365E8C");
            accent = highContrast ? Foreground : mismatch ? ColorBrush("#AA400F")
                : common ? shared : ColorBrush("#5432AB");
            danger = highContrast ? Foreground : ColorBrush("#A42135");
            outline = highContrast ? Foreground : ColorBrush("#65738C");

            var body = new StackPanel { Margin = new Thickness(22, 18, 22, 4) };
            body.Children.Add(Text(title, accent, 13, true));
            body.Children.Add(Text(question, invalid ? danger : common ? shared : accent, 21, true, 8));

            var profiles = new StackPanel();
            profiles.Children.Add(ProfileRow("연결된 게임", game, secondary, Foreground));
            profiles.Children.Add(ProfileRow("게임에 적용된 프로필", applied, secondary, Foreground));
            profiles.Children.Add(ProfileRow("저장할 프로필", saving, accent, common ? shared : accent, true));
            body.Children.Add(new Border
            {
                BorderBrush = outline, BorderThickness = new Thickness(0, 1, 0, 1),
                Margin = new Thickness(0, 14, 0, 12), Padding = new Thickness(0, 5, 0, 5),
                Child = profiles
            });
            body.Children.Add(Text(impact, secondary, 15));
            if (!string.IsNullOrWhiteSpace(differences))
                body.Children.Add(new Border
                {
                    Background = highContrast ? Background : ColorBrush("#F1F4F9"),
                    Margin = new Thickness(0, 12, 0, 0), Padding = new Thickness(13, 10, 13, 10),
                    CornerRadius = new CornerRadius(8), Child = Text(differences, Foreground)
                });

            var back = ActionButton(cancel, MessageBoxResult.Cancel);
            back.IsDefault = true;
            back.IsCancel = true;
            Loaded += (sender, args) => back.Focus();
            var confirm = ActionButton(accept, MessageBoxResult.Yes);
            Panel actions;
            if (discard == null)
            {
                var pair = new Grid();
                pair.ColumnDefinitions.Add(new ColumnDefinition());
                pair.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.5, GridUnitType.Star) });
                Grid.SetColumn(confirm, 1);
                pair.Children.Add(back);
                pair.Children.Add(confirm);
                actions = pair;
            }
            else
            {
                actions = new StackPanel();
                actions.Children.Add(confirm);
                actions.Children.Add(ActionButton(discard, MessageBoxResult.No));
                actions.Children.Add(back);
            }

            // Keep the actions reachable even when a profile name spans many lines.
            actions.Margin = new Thickness(18, 10, 18, 14);
            var footer = Scrollable(actions);
            footer.MaxHeight = MaxHeight * 0.48;
            DockPanel.SetDock(footer, Dock.Bottom);
            var details = Scrollable(body);
            var layout = new DockPanel();
            layout.Children.Add(footer);
            layout.Children.Add(details);
            Content = new Border { BorderBrush = accent, BorderThickness = new Thickness(0, 6, 0, 0), Child = layout };
            PreviewKeyDown += (sender, args) =>
            {
                switch (args.Key)
                {
                    case Key.PageUp: details.PageUp(); break;
                    case Key.PageDown: details.PageDown(); break;
                    case Key.Home: details.ScrollToTop(); break;
                    case Key.End: details.ScrollToBottom(); break;
                    default: return;
                }
                args.Handled = true;
            };
        }

        static ScrollViewer Scrollable(Panel content) => new ScrollViewer
        {
            Content = content, Focusable = false,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };

        static Brush ColorBrush(string hex) => (Brush)new BrushConverter().ConvertFromString(hex);

        static TextBlock Text(string value, Brush color, double size = 14, bool bold = false, double top = 0)
            => new TextBlock
            {
                Text = value, Foreground = color, FontSize = size, TextWrapping = TextWrapping.Wrap,
                FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, Margin = new Thickness(0, top, 0, 0)
            };

        static Grid ProfileRow(string label, string value, Brush caption, Brush color, bool bold = false)
        {
            var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.8, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.Children.Add(Text(label, caption, 14, bold));
            var detail = Text(value, color, 14, true);
            detail.TextAlignment = TextAlignment.Right;
            detail.Margin = new Thickness(12, 0, 0, 0);
            Grid.SetColumn(detail, 1);
            row.Children.Add(detail);
            return row;
        }

        Button ActionButton(string label, MessageBoxResult result)
        {
            bool primary = result == MessageBoxResult.Yes;
            Brush face = highContrast ? SystemColors.ControlBrush : primary ? accent : Background;
            Brush ink = highContrast ? SystemColors.ControlTextBrush : primary ? Brushes.White
                : result == MessageBoxResult.No ? danger : Foreground;
            Brush edge = highContrast ? ink : primary ? accent : outline;

            // An outer focus ring stays visible independently of the button's fill and outline.
            var ring = new FrameworkElementFactory(typeof(Border), "Ring");
            ring.SetValue(Border.BorderThicknessProperty, new Thickness(2));
            ring.SetValue(Border.PaddingProperty, new Thickness(2));
            ring.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
            var surface = new FrameworkElementFactory(typeof(Border), "Surface");
            surface.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            surface.SetValue(Border.BorderBrushProperty, edge);
            surface.SetValue(Border.BackgroundProperty, face);
            surface.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            surface.SetValue(Border.PaddingProperty, new Thickness(9, 9, 9, 9));
            surface.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            ring.AppendChild(surface);
            var template = new ControlTemplate(typeof(Button)) { VisualTree = ring };
            template.Triggers.Add(ButtonState(IsMouseOverProperty,
                highContrast ? SystemColors.HighlightBrush : ColorBrush("#344563"),
                highContrast ? SystemColors.HighlightTextBrush : Brushes.White));
            template.Triggers.Add(ButtonState(Button.IsPressedProperty,
                highContrast ? SystemColors.ControlTextBrush : Foreground,
                highContrast ? SystemColors.ControlBrush : Brushes.White));
            var focus = new Trigger { Property = IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, Foreground, "Ring"));
            template.Triggers.Add(focus);
            var button = new Button
            {
                Template = template, FocusVisualStyle = null, MinHeight = 51, FontWeight = FontWeights.SemiBold,
                Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center }
            };
            // Style setters yield to template triggers, unlike a local foreground value.
            button.Style = new Style(typeof(Button)) { Setters = { new Setter(ForegroundProperty, ink) } };
            AutomationProperties.SetName(button, label);
            button.Click += (sender, args) =>
            {
                Choice = result;
                DialogResult = result == MessageBoxResult.Yes;
            };
            return button;
        }

        static Trigger ButtonState(DependencyProperty state, Brush fill, Brush ink)
        {
            var trigger = new Trigger { Property = state, Value = true };
            trigger.Setters.Add(new Setter(Border.BackgroundProperty, fill, "Surface"));
            trigger.Setters.Add(new Setter(Border.BorderBrushProperty, fill, "Surface"));
            trigger.Setters.Add(new Setter(ForegroundProperty, ink));
            return trigger;
        }
    }
}
