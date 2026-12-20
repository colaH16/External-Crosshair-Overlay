using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using External_Crosshair_Overlay;
using External_Crosshair_Overlay.Config;

class WindowsSmoke
{
    static void Idle()
    {
        Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => {}));
    }

    static void Click(Window window, string name)
    {
        ((Button)window.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    static int[] Draw(OverlayConfig config)
    {
        var sample = new Reticle();
        sample.Apply(config, null, true);
        var size = new Size(3440, 1440);
        sample.Measure(size);
        sample.Arrange(new Rect(size));
        sample.UpdateLayout();
        var image = new RenderTargetBitmap(3440, 1440, 96, 96, PixelFormats.Pbgra32);
        image.Render(sample);
        var pixels = new int[3440 * 1440];
        image.CopyPixels(pixels, 3440 * 4, 0);
        return pixels;
    }

    [STAThread]
    static void Main()
    {
        var app = new Application();
        var main = new ECO_MainGUI();
        main.Show();
        Idle();
        var path = (TextBlock)main.FindName("PathText");
        if (!main.IsVisible || !path.Text.EndsWith(".conf")) throw new Exception("Startup or raw input failed");
        Console.WriteLine("PASS WPF startup and raw input registration");
        var mode = (ComboBox)main.FindName("Mode");
        var arm = (Slider)main.FindName("Arm");
        mode.SelectedIndex = 0;
        arm.Value = 77;
        if (!arm.IsEnabled || ((Slider)main.FindName("Weight")).Value != 2)
            throw new Exception("Length changed thickness");
        mode.SelectedIndex = 2;
        if (arm.IsEnabled) throw new Exception("Monitor reach");
        Console.WriteLine("PASS independent UI controls");

        var hide = (CheckBox)main.FindName("HideOnRightClick");
        var fields = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var state = (InputState)main.GetType().GetField("state", fields).GetValue(main);
        var settings = (OverlayConfig)main.GetType().GetField("config", fields).GetValue(main);
        if (hide.IsChecked != true || !hide.IsEnabled) throw new Exception("Right-click checkbox default");
        state.Buttons(4);
        hide.IsChecked = false;
        if (!state.Visible || settings.HideOnRightClick) throw new Exception("Disable right-click hiding");
        hide.IsChecked = true;
        if (state.Visible || !settings.HideOnRightClick) throw new Exception("Enable right-click hiding");
        state.Buttons(8);
        Console.WriteLine("PASS right-click checkbox updates live state and profile");

        // AC-013: each checkbox updates the live profile independently.
        var top = (CheckBox)main.FindName("ShowTopArm");
        var lineOutline = (CheckBox)main.FindName("ShowLineOutline");
        var dotOutline = (CheckBox)main.FindName("ShowDotOutline");
        top.IsChecked = lineOutline.IsChecked = false;
        if (settings.ShowTopArm || settings.ShowLineOutline || !settings.ShowLeftArm ||
            !settings.ShowRightArm || !settings.ShowBottomArm || !settings.ShowDotOutline ||
            settings.OutlineThickness != 1) throw new Exception("Direction and edge switches");
        dotOutline.IsChecked = false;
        if (settings.ShowDotOutline || settings.DotOutlineThickness != 1)
            throw new Exception("Dot outline switch");
        dotOutline.IsChecked = lineOutline.IsChecked = top.IsChecked = true;
        Console.WriteLine("PASS live direction and outline switches");

        var line = (ColorField)main.FindName("LineFill");
        var edge = (ColorField)main.FindName("LineEdge");
        var dot = (ColorField)main.FindName("DotFill");
        var rim = (ColorField)main.FindName("DotEdge");
        ((Slider)main.FindName("DotBorder")).Value = 3;
        ((ComboBox)dot.FindName("Colors")).SelectedIndex = 4;
        rim.Value = "#ABCDEF";
        Click(main, "MatchDotButton");
        if (rim.Value != "#000000" || line.Value != "#C020FF" || edge.Value != "#000000")
            throw new Exception("Dot-only color match");
        line.Value = "#123456";
        Click(main, "MatchLineButton");
        if (edge.Value != "#123456" || dot.Value != "#000000") throw new Exception("Line-only color match");
        edge.Value = "#789ABC";
        Click(main, "CopyButton");
        if (dot.Value != line.Value || rim.Value != edge.Value ||
            ((Slider)main.FindName("DotBorder")).Value != 3 || ((Slider)main.FindName("LineBorder")).Value != 1)
            throw new Exception("Independent thickness while copying colors");
        dot.Value = "#GG";
        if (((Button)main.FindName("MatchDotButton")).IsEnabled) throw new Exception("Invalid HEX");
        Console.WriteLine("PASS color buttons, presets and validation");

        var overlay = new OverlayCrosshair();
        var sight = (Reticle)overlay.FindName("Sight");
        var config = new OverlayConfig { Opacity = 1 };
        sight.Apply(config, null);
        overlay.Track(new WindowInteropHelper(main).Handle, Reach.Monitor);
        Idle();
        if (!overlay.IsVisible || sight.ActualWidth < 100) throw new Exception("Missing overlay");
        Console.WriteLine("PASS transparent overlay tracking");
        overlay.Close();

        var pixels = Draw(config);
        int violet = unchecked((int)0xFFC020FF);
        if (pixels[720*3440] != violet || pixels[720*3440+3439] != violet ||
            pixels[1720] != violet || pixels[1439*3440+1720] != violet ||
            pixels[720*3440+1720] != violet || pixels[720*3440+1725] != 0 ||
            pixels[720*3440+1727] != unchecked((int)0xFF000000))
            throw new Exception("Unexpected edge, dot, gap or outline");
        Console.WriteLine("PASS 3440x1440 WPF rasterization");
        int center = 720*3440+1720;
        int black = unchecked((int)0xFF000000);
        int cyan = unchecked((int)0xFF00FFFF);
        int red = unchecked((int)0xFFFF0000);
        config.OutlineThickness = 2;
        config.DotOutlineThickness = 3;
        config.OutlineColor = "#FF0000";
        config.DotColor = "#000000";
        config.DotOutlineColor = "#00FFFF";
        pixels = Draw(config);
        if (pixels[center] != black || pixels[center+1] != black || pixels[center+2] != cyan ||
            pixels[center+4] != cyan || pixels[center+5] != 0 || pixels[center+6] != red ||
            pixels[center+7] != red || pixels[center+8] != violet || pixels[center+20+2*3440] != red ||
            pixels[center+20+3*3440] != 0) throw new Exception("Independent outline pixels");
        Console.WriteLine("PASS four separate colors and two outline widths");
        config.OutlineThickness = 0;
        config.Gap = 0;
        pixels = Draw(config);
        if (pixels[center] != black || pixels[center+4] != cyan || pixels[center+5] != violet ||
            pixels[center+10+3440] != 0) throw new Exception("Dot on top, line border off");
        config.Gap = 6;
        config.DotSize = 0;
        config.OutlineThickness = 2;
        pixels = Draw(config);
        if (pixels[center] != 0 || pixels[center+3] != 0 || pixels[center+4] != red)
            throw new Exception("Hidden dot must leave no border");
        Console.WriteLine("PASS overlap and hidden outlines");
        // AC-013: removed components must not leave a colored border behind.
        config = new OverlayConfig { Opacity = 1, ShowTopArm = false };
        pixels = Draw(config);
        if (pixels[1720] != 0 || pixels[1718] != 0 || pixels[center - 20] != violet ||
            pixels[center + 20] != violet || pixels[center + 20*3440] != violet ||
            pixels[center + 20 + 3440] != black) throw new Exception("T shape");
        config.ShowLineOutline = false;
        pixels = Draw(config);
        if (pixels[center + 20 + 3440] != 0 || pixels[center + 2] != black)
            throw new Exception("Line outline only off");
        config.ShowLeftArm = config.ShowRightArm = config.ShowBottomArm = false;
        config.ShowDotOutline = false;
        config.ShowLineOutline = true;
        pixels = Draw(config);
        if (Array.FindAll(pixels, x => x != 0).Length != 16 || pixels[center] != violet)
            throw new Exception("Dot alone");
        Console.WriteLine("PASS T shape, dot only and independent outlines");
        main.Close();
        app.Shutdown();
    }
}
