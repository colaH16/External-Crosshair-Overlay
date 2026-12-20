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

    [STAThread]
    static void Main()
    {
        Application.ResourceAssembly = typeof(ECO_MainGUI).Assembly;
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

        var overlay = new OverlayCrosshair();
        var sight = (Reticle)overlay.FindName("Sight");
        var config = new OverlayConfig { Opacity = 1 };
        sight.Apply(config, null);
        overlay.Track(new WindowInteropHelper(main).Handle, Reach.Monitor);
        Idle();
        if (!overlay.IsVisible || sight.ActualWidth < 100) throw new Exception("Missing overlay");
        Console.WriteLine("PASS transparent overlay tracking");
        overlay.Close();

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
        int violet = unchecked((int)0xFFC020FF);
        if (pixels[720*3440] != violet || pixels[720*3440+3439] != violet ||
            pixels[1720] != violet || pixels[1439*3440+1720] != violet ||
            pixels[720*3440+1720] != violet || pixels[720*3440+1725] != 0 ||
            pixels[720*3440+1727] != unchecked((int)0xFF000000))
            throw new Exception("Unexpected edge, dot, gap or outline");
        Console.WriteLine("PASS 3440x1440 WPF rasterization");
        main.Close();
        app.Shutdown();
    }
}
