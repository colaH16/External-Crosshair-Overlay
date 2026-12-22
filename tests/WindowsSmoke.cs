using System;
using System.IO;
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
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);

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
        sample.Apply(config, true);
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

    // AC-012: the largest gap still leaves real, unscaled segments above and below the dot.
    static void CheckSaveLayout(ECO_MainGUI main, Border banner)
    {
        var root = (FrameworkElement)main.Content;
        var save = (Button)main.FindName("SaveProfile");
        var pages = (TabControl)main.FindName("Pages");
        double width = root.Width, height = root.Height;
        try
        {
            foreach (int clientWidth in new[] { 578, 1068 })
            {
                root.Width = clientWidth;
                root.Height = clientWidth == 578 ? 492 : 910;
                main.UpdateLayout();
                if (clientWidth == 578)
                {
                    var preview = (Reticle)main.FindName("Preview");
                    var configField = typeof(Reticle).GetField("config",
                        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    var original = (SightStyle)configField.GetValue(preview);
                    try
                    {
                        preview.Apply(new SightStyle { DotSize = 32, Gap = 100 }, true);
                        main.UpdateLayout();
                        var dpi = VisualTreeHelper.GetDpi(preview);
                        int w = (int)Math.Round(preview.ActualWidth * dpi.DpiScaleX);
                        int h = (int)Math.Round(preview.ActualHeight * dpi.DpiScaleY);
                        if (w < 242 || h < 242 || pages.ActualWidth < 220)
                            throw new Exception("Compact preview or editor clipped: " + preview.RenderSize);
                        var image = new RenderTargetBitmap(w, h, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
                        image.Render(preview);
                        var px = new int[w * h];
                        image.CopyPixels(px, w * 4, 0);
                        int center = h / 2 * w + w / 2;
                        if (px[center - 120*w] == 0 || px[center + 120*w] == 0 || px[center + 80*w] != 0)
                            throw new Exception("Maximum gap clipped by save failure");
                        Console.WriteLine("PASS compact save failure and maximum gap with both vertical arms");
                    }
                    finally { preview.Apply(original, true); }
                }
                var top = banner.TranslatePoint(new Point(), root);
                var button = save.TranslatePoint(new Point(), root);
                double gap = button.Y - top.Y - banner.ActualHeight;
                if (top.X < -1 || top.Y < 0 || banner.ActualHeight < 30 ||
                    Math.Abs(top.X + banner.ActualWidth - button.X - save.ActualWidth) > 2 ||
                    gap < 0 || gap > 12 || button.Y + save.ActualHeight > root.ActualHeight + 1 ||
                    pages.ActualHeight < 80 || pages.TranslatePoint(new Point(), root).Y + pages.ActualHeight > top.Y + 1)
                    throw new Exception("Save failure not above the save button at " + clientWidth +
                        " px, gap " + gap + ", editor height " + pages.ActualHeight);
            }
        }
        finally { root.Width = width; root.Height = height; main.UpdateLayout(); }
        Console.WriteLine("PASS save failure visible beside save at compact and full sizes");
    }

    static void Layout(ECO_MainGUI main)
    {
        // The hosted desktop can cap HWND sizes below 1120x980. Arrange the actual
        // content within the client area after subtracting chrome and outer margins.
        var root = (FrameworkElement)main.Content;
        var preview = (Reticle)main.FindName("Preview");
        var area = (Grid)main.FindName("PreviewArea");
        var tabs = (TabControl)main.FindName("Pages");
        var shape = (ScrollViewer)main.FindName("ShapeScroll");
        var input = (ScrollViewer)main.FindName("InputScroll");
        var gap = (Slider)main.FindName("Gap");
        var dot = (Slider)main.FindName("Dot");
        var kind = (ComboBox)main.FindName("DotKind");
        root.Width = 1068;
        root.Height = 910;
        gap.Value = 100;
        dot.Value = 32;
        kind.SelectedIndex = 3;
        Idle();
        if (DockPanel.GetDock(area) != Dock.Left || shape.ScrollableHeight > 0 ||
            preview.ActualWidth < 260 || preview.ActualHeight < 260)
            throw new Exception("Full layout: " + preview.RenderSize + " scroll " + shape.ScrollableHeight);
        var line = (Slider)main.FindName("EdgeAlpha");
        if (line.TranslatePoint(new Point(), main).Y >= gap.TranslatePoint(new Point(), main).Y ||
            gap.TranslatePoint(new Point(), main).Y >= kind.TranslatePoint(new Point(), main).Y)
            throw new Exception("Gap must sit between arm and dot settings");
        int w = (int)Math.Round(preview.ActualWidth), h = (int)Math.Round(preview.ActualHeight);
        var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(preview);
        var pixels = new int[w*h];
        bitmap.CopyPixels(pixels, w * 4, 0);
        int center = h/2*w + w/2;
        if (pixels[center - 120*w] == 0 || pixels[center + 120*w] == 0 || pixels[center + 80*w] != 0)
            throw new Exception("Missing arm or wrong gap at maximum dot and gap");
        tabs.SelectedIndex = 1;
        Idle();
        if (input.ScrollableHeight > 0) throw new Exception("Input tab overflow");
        tabs.SelectedIndex = 0;
        root.Width = 688;
        root.Height = 620;
        Idle();
        if (DockPanel.GetDock(area) != Dock.Top || preview.ActualHeight < 260 || shape.ScrollableHeight <= 0)
            throw new Exception("Narrow layout");
        kind.SelectedIndex = 0;
        gap.Value = 6;
        dot.Value = 4;
        root.Width = double.NaN;
        root.Height = double.NaN;
        Idle();
        Console.WriteLine("PASS preview pixels at max gap, gap placement, both tabs and compact layout");
    }

    // AC-050. Exercise the real resource under a different entry assembly without
    // registering a shell icon or relying on any files beside the product EXE.
    static void CheckIcons(ECO_MainGUI main, string file)
    {
        var frame = main.Icon as BitmapFrame;
        if (frame == null || frame.Decoder == null)
            throw new Exception("Missing embedded window icon");
        var load = typeof(ECO_MainGUI).GetMethod("LoadTrayIcon",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        foreach (int px in new[] { 16, 20, 24, 32, 40, 48, 64, 96, 128, 256 })
        {
            bool found = false;
            foreach (var f in frame.Decoder.Frames)
                if (f.PixelWidth == px && f.PixelHeight == px) found = true;
            if (!found) throw new Exception("Window icon missing frame " + px);
            if (px > 48) continue;
            using (var icon = (System.Drawing.Icon)load.Invoke(null,
                new object[] { new System.Drawing.Size(px, px) }))
            {
                if (icon.Width != px || icon.Height != px || icon.Handle == IntPtr.Zero)
                    throw new Exception("Unexpected tray icon size " + px);
                CheckIconPixels(icon);
            }
        }
        using (var icon = System.Drawing.Icon.ExtractAssociatedIcon(file))
            CheckIconPixels(icon);
        Console.WriteLine("PASS AC-050 application, WPF and tray icons at multiple sizes");
    }

    static void CheckIconPixels(System.Drawing.Icon icon)
    {
        if (icon == null) throw new Exception("Missing application icon");
        // Draw the native HICON as the shell does. The standalone Framework
        // test host may use legacy ToBitmap handling for PNG-encoded ICO frames.
        using (var bitmap = new System.Drawing.Bitmap(icon.Width, icon.Height))
        {
            using (var native = System.Drawing.Icon.FromHandle(icon.Handle))
            using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
                graphics.DrawIcon(native, new System.Drawing.Rectangle(0, 0, bitmap.Width, bitmap.Height));
            GC.KeepAlive(icon);
            var violet = bitmap.GetPixel(bitmap.Width / 4, bitmap.Height / 4);
            var arm = bitmap.GetPixel(bitmap.Width / 2, bitmap.Height / 4);
            if (violet.A < 180 || violet.B < violet.R + 40 || violet.B < violet.G + 70 ||
                arm.R < 200 || arm.G < 200 || arm.B < 200)
                throw new Exception("Wrong crosshair colors at " + bitmap.Width + "px: " + violet + " / " + arm);
        }
    }

    // AC-004. InvalidateVisual invalidates arrange. Repeated idle center updates
    // should not do that, while moving by one physical pixel must invalidate it.
    static void StationaryReticle()
    {
        var sight = new Reticle();
        sight.Apply(new OverlayConfig());
        sight.Center(120, 80);
        sight.Measure(new Size(240, 160));
        sight.Arrange(new Rect(0, 0, 240, 160));
        for (int i = 0; i < 100; i++) sight.Center(120, 80);
        if (!sight.IsArrangeValid) throw new Exception("Stationary center invalidated");
        sight.Center(121, 80);
        if (sight.IsArrangeValid) throw new Exception("Moving center failed to invalidate");
        Console.WriteLine("PASS stationary center and one pixel movement");
    }

    // AC-018. Exercise actual mapping and UI actions after the focus check,
    // without synthesizing OS input or relying on the CI foreground window.
    static void PositionKeys(ECO_MainGUI main, OverlayConfig settings, InputState state)
    {
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var apply = main.GetType().GetMethod("ApplyShortcut", flags);
        var bindings = new ShortcutBindings(settings.Shortcuts);
        Action<int> press = key =>
        {
            var action = bindings.Press(key, 0);
            apply.Invoke(main, new object[] { action, System.Diagnostics.Stopwatch.GetTimestamp() });
            bindings.Release(key);
        };
        int x = settings.OffsetX, y = settings.OffsetY;
        press(0xBB);
        if (state.Visible) throw new Exception("Visibility toggle did not hide");
        press(0xBB);
        press(0x27);
        if (!state.Visible || settings.OffsetX != x) throw new Exception("Moved outside adjust mode");
        press(0xBD);
        press(0x27);
        press(0x26);
        if (settings.OffsetX != x + 1 || settings.OffsetY != y - 1) throw new Exception("One pixel step");
        press('A');
        press('S');
        if (settings.OffsetX != x - 9 || settings.OffsetY != y + 9) throw new Exception("Ten pixel step");
        press('D');
        press('W');
        press(0x25);
        press(0x28);
        press(0xBD);
        press('W');
        if (settings.OffsetX != x || settings.OffsetY != y) throw new Exception("Adjustment did not end");
        Console.WriteLine("PASS visibility and position mode, arrows and WASD");
    }

    // AC-039. Use a real hidden HWND and the dispatcher's observation path.
    // A visible window in this process is a completed (ignored) observation.
    static void ObserveStartup(ECO_MainGUI main)
    {
        var fields = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var foreground = main.GetType().GetField("activationWindow", fields);
        var observed = main.GetType().GetField("observedWindow", fields);
        var observe = main.GetType().GetMethod("ObserveWindow", fields);
        var queued = main.GetType().GetField("activationQueued", fields);
        var original = foreground.GetValue(main);
        var startup = new Window { Width = 128, Height = 128, ShowActivated = false };
        try
        {
            var helper = new WindowInteropHelper(startup);
            var handle = helper.EnsureHandle();
            foreground.SetValue(main, new Func<IntPtr>(() => handle));
            observe.Invoke(main, new object[] { handle });
            Idle();
            if ((IntPtr)observed.GetValue(main) == handle)
                throw new Exception("Hidden startup window was cached");
            startup.Show();
            observe.Invoke(main, new object[] { handle });
            Idle();
            if (helper.Handle != handle || (IntPtr)observed.GetValue(main) != handle)
                throw new Exception("Visible startup window was not retried");
            observe.Invoke(main, new object[] { handle });
            if ((bool)queued.GetValue(main))
                throw new Exception("Unchanged window queued another lookup");
            Console.WriteLine("PASS hidden startup retry on same HWND and completed observation caching");
        }
        finally
        {
            foreground.SetValue(main, original);
            startup.Close();
        }
    }

    // AC-036, AC-043: exercise the real editor against a private throwaway store.
    // AC-043/019. Use real top-level HWNDs from the same process without
    // creating a second executable, activating external apps or sending input.
    static void SiblingWindows(ECO_MainGUI main)
    {
        int self;
        using (var process = System.Diagnostics.Process.GetCurrentProcess()) self = process.Id;
        var flags = System.Reflection.BindingFlags.NonPublic;
        var enumerate = main.GetType().GetMethod("EnumerateTargets", flags | System.Reflection.BindingFlags.Static);
        var production = main.GetType().GetMethod("RunningWindows", flags | System.Reflection.BindingFlags.Instance);
        Func<int, bool> sameProcess = pid => pid == self;
        Func<System.Collections.IEnumerable, System.Collections.Generic.List<IntPtr>> handles = rows =>
        {
            var result = new System.Collections.Generic.List<IntPtr>();
            foreach (object row in rows)
                result.Add((IntPtr)row.GetType().GetProperty("Handle").GetValue(row, null));
            return result;
        };
        Func<System.Collections.Generic.List<IntPtr>> find = () => handles(
            (System.Collections.IEnumerable)enumerate.Invoke(null, new object[] { sameProcess }));
        var first = new Window { Title = "Game A", Width = 180, Height = 120, ShowActivated = false };
        var second = new Window { Title = "Game B", Width = 180, Height = 120, ShowActivated = false };
        var owned = new Window { Title = "Dialog", Width = 120, Height = 100, ShowActivated = false };
        var hidden = new Window { Title = "Hidden", ShowActivated = false };
        var tool = new Window { Title = "Tool", WindowStyle = WindowStyle.ToolWindow,
            Width = 120, Height = 100, ShowActivated = false };
        var overlay = new OverlayCrosshair();
        try
        {
            first.Show();
            second.Show();
            owned.Owner = first;
            owned.Show();
            tool.Show();
            var a = new WindowInteropHelper(first).Handle;
            var b = new WindowInteropHelper(second).Handle;
            var h = new WindowInteropHelper(hidden).EnsureHandle();
            second.WindowState = WindowState.Minimized;
            Idle();
            var candidates = find();
            if (!candidates.Contains(a) || !candidates.Contains(b) || candidates.Contains(h) ||
                candidates.Contains(new WindowInteropHelper(owned).Handle) ||
                candidates.Contains(new WindowInteropHelper(tool).Handle))
                throw new Exception("Sibling, hidden, owned or tool window filtering");
            var normal = handles((System.Collections.IEnumerable)production.Invoke(main, null));
            if (normal.Contains(a) || normal.Contains(b)) throw new Exception("Included own windows");
            var sight = (Reticle)overlay.FindName("Sight");
            sight.Apply(new OverlayConfig());
            overlay.Track(a, Reach.Game);
            if (!overlay.IsVisible) throw new Exception("Tracking first sibling");
            // AC-006/007. Simulate a window manager move behind the tracker's back.
            var origin = overlay.PointToScreen(new Point());
            if (!SetWindowPos(new WindowInteropHelper(overlay).Handle, IntPtr.Zero,
                (int)origin.X + 31, (int)origin.Y + 29, 0, 0, 0x15) ||
                overlay.PointToScreen(new Point()) == origin)
                throw new Exception("Could not displace overlay");
            overlay.Track(a, Reach.Game);
            if (overlay.PointToScreen(new Point()) != origin) throw new Exception("Stale overlay bounds");
            Console.WriteLine("PASS repair displaced overlay without moving game");
            overlay.Track(b, Reach.Game);
            if (overlay.IsVisible) throw new Exception("Minimized target did not hide");
            second.WindowState = WindowState.Normal;
            Idle();
            overlay.Track(b, Reach.Game);
            if (!overlay.IsVisible) throw new Exception("Restored target stayed hidden");
            second.Close();
            second = null;
            overlay.Track(b, Reach.Game);
            candidates = find();
            if (overlay.IsVisible || !candidates.Contains(a) || candidates.Contains(b))
                throw new Exception("Closed sibling left a stale target");
            Console.WriteLine("PASS sibling windows, self filter, minimize, restore and exit");
        }
        finally
        {
            overlay.Close();
            tool.Close();
            hidden.Close();
            owned.Close();
            if (second != null) second.Close();
            first.Close();
        }
    }

    // AC-039/043. Matching uses PID and HWND, so each simulated game needs its own window.
    static object WindowRow(Type type, string game, Window window)
    {
        var row = Activator.CreateInstance(type, true);
        type.GetProperty("Game").SetValue(row, game, null);
        type.GetProperty("Title").SetValue(row, "Test " + game, null);
        using (var process = System.Diagnostics.Process.GetCurrentProcess())
            type.GetProperty("Id").SetValue(row, process.Id, null);
        type.GetProperty("Handle").SetValue(row, new WindowInteropHelper(window).Handle, null);
        return row;
    }

    // AC-018. Mismatched profiles block adjustment without blocking display shortcuts.
    static void CheckMismatchedShortcuts(ECO_MainGUI main, OverlayConfig edit, OverlayConfig output)
    {
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var apply = main.GetType().GetMethod("ApplyShortcut", flags);
        Action<InputAction> press = key =>
            apply.Invoke(main, new object[] { key, System.Diagnostics.Stopwatch.GetTimestamp() });
        int editX = edit.OffsetX, outputX = output.OffsetX;
        press(InputAction.Adjust);
        press(InputAction.Right);
        if ((bool)main.GetType().GetField("adjusting", flags).GetValue(main) ||
            edit.OffsetX != editX || output.OffsetX != outputX)
            throw new Exception("Position shortcut edited a mismatched profile");
        var state = (InputState)main.GetType().GetField("state", flags).GetValue(main);
        state.SyncButtons(0);
        press(InputAction.ToggleHide);
        if (state.Visible) throw new Exception("Profile mismatch blocked hide");
        press(InputAction.ToggleHide);
        if (!state.Visible) throw new Exception("Profile mismatch blocked show");
        Console.WriteLine("PASS position blocked and visibility toggled while editing another profile");
    }

    // AC-047. Exercise the confirmation summary without opening a modal window.
    static void ProfileSummary()
    {
        var method = typeof(ECO_MainGUI).Assembly.GetType("External_Crosshair_Overlay.ProfileChanges", true)
            .GetMethod("Describe", new[] { typeof(OverlayConfig), typeof(OverlayConfig) });
        var before = new OverlayConfig { Alternate = new SightStyle(), UseAlternate = true };
        var after = new OverlayConfig { Alternate = new SightStyle(), UseAlternate = true };
        Func<string> describe = () => (string)method.Invoke(null, new object[] { before, after });
        if (describe() != "") throw new Exception("Equal profiles produced a change summary");
        after.Thickness = 8;
        after.Alternate.Thickness = 17;
        after.OffsetX = -13;
        after.AlternateDelayMs[1] = 375;
        after.Shortcuts = new[] { new Shortcut(75, InputAction.ToggleHide, 3) };
        string summary = describe();
        if (!summary.Contains("\uC2ED\uC790\uC120 \uB450\uAED8") || !summary.Contains("2 px \u2192 8 px") ||
            !summary.Contains("\uBCF4\uC870") || !summary.Contains("2 px \u2192 17 px") ||
            !summary.Contains("-13 px") || !summary.Contains("375 ms") ||
            !summary.Contains("Ctrl+Shift+K") || summary.Contains("\uC911\uC559 \uC810 \uD06C\uAE30"))
            throw new Exception("Missing changes or unchanged fields in profile summary: " + summary);
        // AC-047. Materialize the real WPF button templates without opening a modal.
        var type = typeof(ECO_MainGUI).Assembly.GetType("External_Crosshair_Overlay.ProfilePrompt", true);
        foreach (bool closing in new[] { false, true })
        {
            var prompt = (Window)Activator.CreateInstance(type, new object[] {
                "Confirm", "Save?", "Game.exe", "Game.exe", "Shared", "Scope", summary,
                "Save", closing ? "Discard" : null, "Cancel", true, true, false });
            var content = (Border)prompt.Content;
            content.Measure(new Size(520, 482));
            content.Arrange(new Rect(0, 0, 520, 482));
            var footer = (ScrollViewer)((DockPanel)content.Child).Children[0];
            var buttons = ((Panel)footer.Content).Children;
            int cancel = 0;
            foreach (Button button in buttons)
            {
                button.ApplyTemplate();
                if (button.IsDefault && button.IsCancel) cancel++;
                if (button.IsDefault != button.IsCancel || button.Template.FindName("Surface", button) == null)
                    throw new Exception("Unsafe prompt button or missing surface");
            }
            if (cancel != 1 || buttons.Count != (closing ? 3 : 2) ||
                (MessageBoxResult)type.GetProperty("Choice").GetValue(prompt, null) != MessageBoxResult.Cancel)
                throw new Exception("Unsafe default prompt choice");
            prompt.Close();
        }
        Console.WriteLine("PASS AC-047 real confirmation templates and safe defaults");
        Console.WriteLine("PASS confirmation summary shows only changed fields with old and new values");
    }

    // AC-049. The caller has just saved Other.exe with primary 6 and alternate 17.
    static void CopyPrimary(ECO_MainGUI main, ConfigSaver store, OverlayConfig draft)
    {
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var prompt = main.GetType().GetField("confirmCopy", flags);
        var editor = (ComboBox)main.FindName("EditorChoice");
        var copy = (Button)main.FindName("CopyPrimaryButton");
        var weight = (Slider)main.FindName("Weight");
        var line = (ColorField)main.FindName("LineFill");
        var root = (FrameworkElement)main.Content;
        var tabs = (TabControl)main.FindName("Pages");
        int oldPage = tabs.SelectedIndex, calls = 0;
        bool allow = false;
        prompt.SetValue(main, new Func<bool>(() => { calls++; return allow; }));
        string file = File.ReadAllText(store.FilePath);
        try
        {
            tabs.SelectedIndex = 0;
            editor.SelectedIndex = 0;
            if (copy.Visibility != Visibility.Collapsed) throw new Exception("Copy exposed on primary");
            weight.Value = 8;
            editor.SelectedIndex = 1;
            weight.Value = 15;
            var original = line.Value;
            line.Value = "#ZZ";
            Click(main, "CopyPrimaryButton");
            if (calls != 0 || line.Value != "#ZZ" || draft.Alternate.Thickness != 15)
                throw new Exception("Copy lost invalid color");
            line.Value = original;
            var arm = (TextBox)main.FindName("ArmText");
            var length = arm.GetBindingExpression(TextBox.TextProperty);
            arm.SetCurrentValue(TextBox.TextProperty, "bad");
            length.UpdateSource();
            Click(main, "CopyPrimaryButton");
            if (calls != 0 || arm.Text != "bad") throw new Exception("Copy lost invalid length");
            length.UpdateTarget();
            var capture = typeof(ConfigSaver).GetMethod("Snapshot", flags | System.Reflection.BindingFlags.Static);
            Func<string> snapshot = () => (string)capture.Invoke(null, new object[] { draft });
            string before = snapshot();
            Click(main, "CopyPrimaryButton");
            if (calls != 1 || before != snapshot()) throw new Exception("Copy cancellation lost draft");
            allow = true;
            Click(main, "CopyPrimaryButton");
            var preview = (Reticle)main.FindName("Preview");
            if (calls != 2 || draft.Thickness != 8 || !draft.Alternate.HasSameAppearance(draft) ||
                editor.SelectedIndex != 1 || weight.Value != 8 ||
                typeof(Reticle).GetField("config", flags).GetValue(preview) != draft.Alternate)
                throw new Exception("Copy did not use current unsaved primary or refresh preview");
            Console.WriteLine("PASS invalid appearance, cancelled overwrite and primary draft copy");

            var general = (TabItem)main.FindName("GeneralTab");
            var notice = (TextBlock)main.FindName("CopyNotice");
            var scroll = (ScrollViewer)main.FindName("ShapeScroll");
            var mode = (ComboBox)main.FindName("Mode");
            Func<FrameworkElement, Rect> bounds = el => new Rect(el.TranslatePoint(new Point(), root), el.RenderSize);
            string after = snapshot();
            foreach (var width in new[] { 1068, 578 })
            {
                root.Width = width;
                root.Height = width == 578 ? 492 : 910;
                Idle();
                copy.BringIntoView();
                Idle();
                Rect button = bounds(copy), sight = bounds(preview), menu = bounds(mode);
                double x = scroll.HorizontalOffset, y = scroll.VerticalOffset;
                Action stable = () => {
                    main.UpdateLayout();
                    if (bounds(copy) != button || bounds(preview) != sight || bounds(mode) != menu ||
                        scroll.HorizontalOffset != x || scroll.VerticalOffset != y)
                        throw new Exception("Copy notice shifted layout at " + width);
                };
                if (!copy.IsVisible || !copy.IsEnabled || notice.IsVisible) throw new Exception("Unexpected copy state");
                for (int i = 0; i < 2; i++)
                {
                    Click(main, "CopyPrimaryButton");
                    stable();
                    if (!notice.IsVisible || notice.IsHitTestVisible || notice.ActualWidth < 1 ||
                        bounds(notice).Left < bounds(general).Right || bounds(notice).Right > bounds(tabs).Right + 1 ||
                        bounds(notice).Bottom > button.Top || calls != 2 || after != snapshot())
                        throw new Exception("Notice outside tab strip or same-value copy modified draft at " + width);
                }
                main.GetType().GetMethod("HideCopyNotice", flags).Invoke(main, null);
                stable();
                if (notice.IsVisible) throw new Exception("Copy notice did not clear");
            }
            Console.WriteLine("PASS same appearance notice stays beside tabs without moving settings at both sizes");
            Click(main, "CopyPrimaryButton");
            ((CheckBox)main.FindName("ShowDot")).IsChecked = false;
            if (notice.IsVisible || !draft.ShowDot || draft.Alternate.ShowDot ||
                draft.Alternate.Gap != draft.Gap || file != File.ReadAllText(store.FilePath))
                throw new Exception("Dot edit leaked or copy unexpectedly saved");
            var saved = new ConfigSaver(Path.Combine(Path.GetDirectoryName(store.FilePath), "Copy.exe"), false);
            saved.Save(draft);
            var restored = saved.Load("Other.exe");
            if (!restored.ShowDot || restored.Alternate.ShowDot || restored.Thickness != 8 ||
                restored.Alternate.Thickness != 8 || restored.Gap != restored.Alternate.Gap)
                throw new Exception("Independent dot not retained after reload");
            Click(main, "RevertProfile");
            editor.SelectedIndex = 1;
            if (weight.Value != 17) throw new Exception("Copy changed saved baseline");
            Console.WriteLine("PASS independent alternate dot, file isolation, reload and revert after copy");
        }
        finally
        {
            prompt.SetValue(main, null);
            root.Width = root.Height = double.NaN;
            tabs.SelectedIndex = oldPage;
            Idle();
        }
    }

    static void Profiles(ECO_MainGUI main)
    {
        var fields = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var guest = new Window { Width = 128, Height = 128, ShowActivated = false };
        var otherGame = new Window { Width = 128, Height = 128, ShowActivated = false };
        var second = new Window { Width = 128, Height = 128, ShowActivated = false };
        Directory.CreateDirectory(root);
        try
        {
            var store = new ConfigSaver(Path.Combine(root, "test.exe"), false);
            store.Save(new OverlayConfig { Game = "Offline.exe", Thickness = 7, LinkDotColors = true,
                Image = "missing-legacy-image.png", ImageScale = 2.5, ImageOpacity = 0,
                DotColor = "#00ABCD", DotOutlineColor = "#765432" });
            store.Save(new OverlayConfig { Game = "Other.exe", Thickness = 9, Reach = Reach.Fixed });
            store.SetDetection("Offline.exe", true);
            store.SetDetection("Other.exe", true);
            main.GetType().GetField("store", fields).SetValue(main, store);
            var prompt = main.GetType().GetField("askBeforeLeaving", fields);
            // AC-047. Never show a real confirmation or write-error dialog in the smoke host.
            // A nonzero count between operations is an unexpected prompt on a silent path.
            var answer = MessageBoxResult.Yes;
            int prompts = 0;
            prompt.SetValue(main, new Func<MessageBoxResult>(() => { prompts++; return answer; }));
            Action<MessageBoxResult, Action> confirmOnce = (response, operation) =>
            {
                if (prompts != 0) throw new Exception("Unexpected confirmation before " + response);
                answer = response;
                try { operation(); }
                finally { answer = MessageBoxResult.Yes; }
                if (prompts != 1) throw new Exception("Expected one confirmation for " + response + ", got " + prompts);
                prompts = 0;
            };
            var report = main.GetType().GetField("showSaveError", fields);
            report.SetValue(main, new Action<string>(message => { throw new Exception("Unexpected save error: " + message); }));
            Action save = () => Click(main, "SaveProfile");
            Action closeToTray = () => { main.Close(); Idle(); };
            var list = (ComboBox)main.FindName("Targets");
            var games = (ComboBox)main.FindName("DetectionGames");
            var detect = (CheckBox)main.FindName("AutoDetect");
            Func<OverlayConfig> edit = () => (OverlayConfig)main.GetType().GetField("config", fields).GetValue(main);
            Func<OverlayConfig> output = () => (OverlayConfig)main.GetType().GetProperty("Output", fields).GetValue(main, null);
            Func<bool> dirty = () => (bool)main.GetType().GetProperty("HasChanges", fields).GetValue(main, null);
            // AC-033/036/046. Verify the scope and reason separately from the
            // transient status line and the file-error dialog.
            var banner = (Border)main.FindName("SaveFailure");
            var bannerTitle = (TextBlock)main.FindName("SaveFailureTitle");
            var bannerDetail = (TextBlock)main.FindName("SaveFailureDetail");
            Func<string> failureDetail = () =>
            {
                if (banner.Visibility != Visibility.Visible ||
                    !bannerTitle.Text.Contains("\uC800\uC7A5 \uC2E4\uD328") ||
                    !bannerTitle.Text.Contains("\uC774 \uD504\uB85C\uD544") ||
                    !bannerTitle.Text.Contains("\uD558\uB098\uB3C4 \uC800\uC7A5\uB418\uC9C0") ||
                    String.IsNullOrWhiteSpace(bannerDetail.Text))
                    throw new Exception("Save failure must identify the whole unsaved profile and its cause");
                return bannerDetail.Text;
            };
            if (banner.Visibility != Visibility.Collapsed) throw new Exception("Unexpected initial save failure");
            var weight = (Slider)main.FindName("Weight");
            var action = (Button)main.FindName("OpenTarget");
            Click(main, "RefreshTargets");
            if (list.Items.Groups == null || list.Items.Groups.Count == 0 ||
                ((System.Windows.Data.CollectionViewGroup)list.Items.Groups[0]).ItemCount != 3)
                throw new Exception("Missing default or saved game group");
            confirmOnce(MessageBoxResult.No, () => list.SelectedIndex = 1);
            var saveLabel = (TextBlock)main.FindName("SaveLabel");
            var profileTitle = (TextBlock)main.FindName("Profile");
            var connected = (TextBlock)main.FindName("ConnectedGame");
            var applied = (TextBlock)main.FindName("AppliedProfile");
            var draft = (TextBlock)main.FindName("DraftStatus");
            var impact = (TextBlock)main.FindName("SaveImpact");
            var previewArea = (Grid)main.FindName("PreviewArea");
            var previewBackground = previewArea.Background;
            var frame = (Border)main.FindName("PreviewFrame");
            var saveButton = (Button)main.FindName("SaveProfile");
            Func<Color> accent = () =>
            {
                if (previewArea.Background != previewBackground || frame.Background != null || frame.IsHitTestVisible)
                    throw new Exception("Profile status must not tint or intercept the preview");
                var frameColor = ((SolidColorBrush)frame.BorderBrush).Color;
                if (!SystemParameters.HighContrast && frameColor != ((SolidColorBrush)saveButton.Background).Color)
                    throw new Exception("Preview edge and save button disagree on the editor state");
                return frameColor;
            };
            var dedicatedAccent = accent();
            Func<bool> draftShown = () => draft.IsVisible && draft.Text.Contains("\uC800\uC7A5\uB418\uC9C0 \uC54A\uC740 \uBCC0\uACBD \uC0AC\uD56D");
            Func<TextBlock, string, bool> names = (label, game) =>
                label.Text.IndexOf(game, StringComparison.OrdinalIgnoreCase) >= 0;
            if (action.IsEnabled || saveLabel.Text != "Offline.exe \uC804\uC6A9 \uD504\uB85C\uD544 \uC800\uC7A5" ||
                !profileTitle.Text.Contains("Offline.exe") || names(connected, "Offline.exe") || draftShown())
                throw new Exception("Saved profile must open on selection");
            if (weight.Value != 7 || prompts != 0 || list.SelectedIndex != 1 ||
                main.GetType().GetField("target", fields).GetValue(main) != null)
                throw new Exception("Offline profile should not connect to a window");
            // AC-010: reopen a linked profile, then unlock its own saved colors.
            var link = (CheckBox)main.FindName("LinkDotColors");
            var fill = (ColorField)main.FindName("DotFill");
            var edge = (ColorField)main.FindName("DotEdge");
            if (link.IsChecked != true || fill.IsEnabled || edge.IsEnabled ||
                fill.Value != "#C020FF" || edge.Value != "#000000") throw new Exception("Reload link");
            link.IsChecked = false;
            if (fill.Value != "#00ABCD" || edge.Value != "#765432") throw new Exception("Reload original colors");
            Console.WriteLine("PASS linked profile reopens and restores hidden pair");
            weight.Value = 13;
            Click(main, "RefreshTargets");
            if (weight.Value != 13 || list.SelectedIndex != 1 || prompts != 0)
                throw new Exception("Same game or refresh lost edits");
            Console.WriteLine("PASS saved games first and offline editing without attachment");

            // AC-039. Retry the list independently of foreground changes and Open retries.
            var reloadDue = main.GetType().GetField("reloadDue", fields);
            var retryReload = main.GetType().GetMethod("RetryReload", fields);
            var observed = main.GetType().GetField("observedWindow", fields);
            var registrations = (System.Collections.Generic.HashSet<string>)
                main.GetType().GetField("detectionTargets", fields).GetValue(main);
            var originalRows = list.ItemsSource;
            using (File.Open(store.FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Click(main, "RefreshTargets");
                for (int i = 0; i < 7; ++i)
                {
                    if ((long)reloadDue.GetValue(main) == 0 || list.ItemsSource != originalRows ||
                        !registrations.Contains("Offline.exe") || weight.Value != 13)
                        throw new Exception("Locked refresh erased registrations, draft or retry");
                    reloadDue.SetValue(main, 1L);
                    retryReload.Invoke(main, null);
                }
            }
            store.SetDetection("Other.exe", false);
            store.SetDetection("New.exe", true);
            observed.SetValue(main, new WindowInteropHelper(main).Handle);
            reloadDue.SetValue(main, 1L);
            retryReload.Invoke(main, null);
            if ((long)reloadDue.GetValue(main) != 0 || (IntPtr)observed.GetValue(main) != IntPtr.Zero ||
                registrations.Contains("Other.exe") || !registrations.Contains("New.exe") ||
                weight.Value != 13 || list.SelectedIndex != 1 || prompts != 0)
                throw new Exception("List retry failed to restore the current registrations or draft");
            store.SetDetection("New.exe", false);
            store.SetDetection("Other.exe", true);
            Click(main, "RefreshTargets");
            Console.WriteLine("PASS locked list retains draft and reloads latest registrations for same HWND");

            // AC-043: one saved row offers edit and connect for the same real HWND.
            var profile = list.Items[1];
            var connect = (Button)main.FindName("ConnectSaved");
            if (connect.Visibility != Visibility.Collapsed) throw new Exception("Offline connect");
            var rowType = list.Items[1].GetType();
            guest.Show();
            otherGame.Show();
            var live = WindowRow(rowType, "OFFLINE.EXE", main);
            var foreign = WindowRow(rowType, "Other.exe", otherGame);
            var rows = (System.Collections.IList)Activator.CreateInstance(typeof(System.Collections.Generic.List<>).MakeGenericType(rowType));
            var windows = (System.Collections.IList)Activator.CreateInstance(rows.GetType());
            for (int i = 0; i < 3; i++) rows.Add(list.Items[i]);
            windows.Add(live);
            var other = WindowRow(rowType, "Unregistered.exe", guest);
            windows.Add(other);
            main.GetType().GetMethod("BindTargets", fields).Invoke(main, new object[] { rows, windows });
            if (list.Items.Count != 4 || list.Items.Groups.Count != 2 || list.Items[3] != other)
                throw new Exception("Duplicate saved row or missing unregistered window");
            list.SelectedItem = other;
            if (((Button)main.FindName("SaveProfile")).IsEnabled || ((TabControl)main.FindName("Pages")).IsEnabled)
                throw new Exception("Unconnected candidate must not edit the wrong profile");
            list.SelectedItem = profile;
            if (!((Button)main.FindName("SaveProfile")).IsEnabled || !((TabControl)main.FindName("Pages")).IsEnabled)
                throw new Exception("Saved editor not restored");
            if (connect.Visibility != Visibility.Visible || action.IsEnabled ||
                !rowType.GetProperty("Title").GetValue(profile, null).ToString().Contains("\uC2E4\uD589 \uC911"))
                throw new Exception("Expected both actions on a single saved row");
            Click(main, "ConnectSaved");
            var attached = main.GetType().GetField("target", fields);
            if (attached.GetValue(main) != live || weight.Value != 13 || prompts != 0)
                throw new Exception("Live connection replaced pending edits");
            if (!action.IsEnabled) throw new Exception("Cannot disconnect for editing");
            Click(main, "OpenTarget");
            if (attached.GetValue(main) != null || weight.Value != 13 || prompts != 0)
                throw new Exception("Offline transition replaced pending edits");
            Console.WriteLine("PASS merged saved row preserves edits across attach and detach");

            confirmOnce(MessageBoxResult.Cancel, () => list.SelectedIndex = 2);
            if (list.SelectedIndex != 1 || weight.Value != 13 || prompts != 0)
                throw new Exception("Cancel must restore current selection");
            var line = (ColorField)main.FindName("LineFill");
            string color = line.Value;
            line.Value = "#ZZ";
            confirmOnce(MessageBoxResult.Yes, () => list.SelectedIndex = 2);
            if (list.SelectedIndex != 1 || store.Load("Offline.exe").Thickness != 7 || prompts != 0)
                throw new Exception("Failed validation must prevent transition");
            string colorReason = failureDetail();
            if (!colorReason.Contains("\uC0C9\uC0C1") && !colorReason.Contains("#RRGGBB"))
                throw new Exception("Invalid color missing from save failure");
            line.Value = color;
            var originalReport = report.GetValue(main);
            string failure = null;
            report.SetValue(main, new Action<string>(message => failure = message));
            string originalFile = File.ReadAllText(store.FilePath);
            try
            {
                using (File.Open(store.FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
                    Click(main, "SaveProfile");
            }
            finally { report.SetValue(main, originalReport); }
            string lockReason = failureDetail();
            if (lockReason == colorReason || (!lockReason.Contains("\uC0AC\uC6A9 \uC911") &&
                !lockReason.Contains("\uC7A0\uAE08")))
                throw new Exception("File lock must replace the previous color error in the banner");
            if (failure == null || !failure.Contains(store.FilePath) || !failure.Contains("\uC0AC\uC6A9 \uC911") ||
                !dirty() || weight.Value != 13 || list.SelectedIndex != 1 || originalFile != File.ReadAllText(store.FilePath))
                throw new Exception("Locked file must retain the draft and identify the file in use");
            Console.WriteLine("PASS locked file error, original and draft");
            var backupPath = store.FilePath + ".bak";
            var previousBackup = File.ReadAllBytes(backupPath);
            string future = "<ArrayOfOverlayConfig schemaVersion='2'/>";
            File.WriteAllText(backupPath, future);
            failure = null;
            report.SetValue(main, new Action<string>(message => failure = message));
            try { Click(main, "SaveProfile"); }
            finally { report.SetValue(main, originalReport); }
            if (!failureDetail().Contains(".bak") || failure == null || !failure.Contains(store.FilePath) ||
                File.ReadAllText(backupPath) != future || File.ReadAllText(store.FilePath) != originalFile ||
                !dirty() || weight.Value != 13)
                throw new Exception("Newer backup lost or save advice missing");
            File.WriteAllBytes(backupPath, previousBackup);
            Console.WriteLine("PASS newer backup blocks editor save with advice and retains both files and draft");
            var deleted = store.Load("Offline.exe", true);
            store.DeleteGame("Offline.exe");
            string afterDelete = File.ReadAllText(store.FilePath);
            failure = null;
            report.SetValue(main, new Action<string>(message => failure = message));
            try { Click(main, "SaveProfile"); }
            finally { report.SetValue(main, originalReport); }
            string conflict = failureDetail();
            if (!conflict.Contains("\uC0AD\uC81C") || !conflict.Contains("\uBAA9\uB85D") ||
                failure == null || !failure.Contains(store.FilePath) || !dirty() ||
                weight.Value != 13 || File.ReadAllText(store.FilePath) != afterDelete)
                throw new Exception("Deleted game missing from banner or silently recreated");
            store.SaveEditor(deleted, true);
            Console.WriteLine("PASS external deletion preserves draft and explains recovery at Save");
            confirmOnce(MessageBoxResult.Yes, () => list.SelectedIndex = 2);
            if (weight.Value != 9 || list.SelectedIndex != 2 || prompts != 0 ||
                store.Load("Offline.exe").Thickness != 13 || store.Load("Default").Thickness != 2)
                throw new Exception("Save must use the old key and then change profile");
            if (banner.Visibility != Visibility.Collapsed) throw new Exception("Save failure leaked into next editor");
            Console.WriteLine("PASS profile-wide color and file-lock errors with independent dialog details");
            var legacy = store.Load("Offline.exe");
            if (legacy.Image != "missing-legacy-image.png" || legacy.ImageScale != 2.5 || legacy.ImageOpacity != 0 ||
                main.FindName("PictureName") != null || main.FindName("Scale") != null || main.FindName("Alpha") != null)
                throw new Exception("Legacy image controls or data loss");
            Console.WriteLine("PASS legacy image settings survive a shape-only edit");
            weight.Value = 6;
            confirmOnce(MessageBoxResult.Cancel, main.Close);
            if (!main.IsVisible || !dirty() || weight.Value != 6 || store.Load("Other.exe").Thickness != 9)
                throw new Exception("Cancelled exit lost or saved the draft");
            Click(main, "SaveProfile");
            if (prompts != 0 || dirty() || store.Load("Other.exe").Thickness != 6)
                throw new Exception("Disconnected dedicated save should be immediate");
            // AC-047. Fixing an invalid input back to the saved value needs no write.
            var originalHex = line.Value;
            var cleanRetryFile = File.ReadAllText(store.FilePath);
            line.Value = "#ZZ";
            save();
            failureDetail();
            line.Value = originalHex;
            save();
            if (dirty() || banner.Visibility != Visibility.Collapsed || prompts != 0 ||
                cleanRetryFile != File.ReadAllText(store.FilePath))
                throw new Exception("Correcting to the original value left a stale failure or rewrote settings");
            Console.WriteLine("PASS clean retry retires the earlier validation failure");
            list.SelectedIndex = 0;
            if (weight.Value != 2 || saveLabel.Text.Contains("Other.exe"))
                throw new Exception("Default must open on selection");
            list.SelectedIndex = 2;
            var alt = (CheckBox)main.FindName("EnableAlternate");
            var editor = (ComboBox)main.FindName("EditorChoice");
            alt.IsChecked = true;
            weight.Value = 17;
            Click(main, "SaveProfile");
            Idle();
            var saved = store.Load("Other.exe", true);
            if (list.SelectedIndex != 2 || editor.SelectedIndex != 1 || weight.Value != 17 ||
                !saveLabel.Text.Contains("Other.exe") || !profileTitle.Text.Contains("Other.exe") ||
                saved.Thickness != 6 || saved.Alternate.Thickness != 17 ||
                store.Load("Default").Thickness != 2 || store.Load("Offline.exe").Thickness != 13)
                throw new Exception("Save reset profile or changed unrelated values");
            Console.WriteLine("PASS select saved profile directly, save alternate and protect defaults");

            CopyPrimary(main, store, edit());

            // AC-039. Simulate foreground choices on real live HWNDs without stealing focus.
            var auto = main.GetType().GetMethod("AutoConnect", fields);
            var chosen = IntPtr.Zero;
            Func<IntPtr> active = () => chosen;
            Action<object> activate = candidate =>
            {
                chosen = (IntPtr)rowType.GetProperty("Handle").GetValue(candidate, null);
                auto.Invoke(main, new object[] { candidate, active });
            };
            activate(other);
            if (attached.GetValue(main) != null || list.SelectedIndex != 2)
                throw new Exception("Unregistered foreground changed selected profile");

            // AC-036, AC-039. Edit the binding target without firing LostFocus.
            var arm = (Slider)main.FindName("Arm");
            var length = (TextBox)main.FindName("ArmText");
            var binding = length.GetBindingExpression(TextBox.TextProperty);
            length.SetCurrentValue(TextBox.TextProperty, "173");
            activate(live);
            if (!binding.IsDirty || arm.Value == 173 || length.Text != "173" ||
                attached.GetValue(main) != live || output().Thickness != 13 || list.SelectedIndex != 2 || prompts != 0)
                throw new Exception("Lost uncommitted length on automatic switch");
            activate(foreign);
            if (attached.GetValue(main) != foreign || output().Thickness != 6 || length.Text != "173" || !binding.IsDirty)
                throw new Exception("Same game should retain pending length");
            length.SetCurrentValue(TextBox.TextProperty, "bad");
            binding.UpdateSource();
            activate(live);
            // AC-022/036. Preserve invalid text in its own preset even if lengths match.
            editor.SelectedIndex = 0;
            if (editor.SelectedIndex != 1 || weight.Value != 17)
                throw new Exception("Invalid length crossed preset boundary");
            if (!Validation.GetHasError(length) || length.Text != "bad" || prompts != 0 ||
                attached.GetValue(main) != live || output().Thickness != 13 || list.SelectedIndex != 2)
                throw new Exception("Invalid length must protect the editor while switching output");
            Click(main, "SaveProfile");
            if (!failureDetail().Contains("4096") || length.Text != "bad")
                throw new Exception("Invalid length missing from save failure");
            length.SetCurrentValue(TextBox.TextProperty, "173");
            binding.UpdateSource();
            if (arm.Value != 173 || Validation.GetHasError(length)) throw new Exception("Length correction");
            confirmOnce(MessageBoxResult.Yes, save);
            if (store.Load("Other.exe").Alternate.Length != 173 || output().Thickness != 13 ||
                attached.GetValue(main) != live || list.SelectedIndex != 2)
                throw new Exception("Corrected length save changed the connected profile");
            Console.WriteLine("PASS pending length, same game, invalid input and correction");

            weight.Value = 18;
            activate(foreign);
            if (attached.GetValue(main) != foreign || output().Alternate.Thickness != 18)
                throw new Exception("Returning to the edited profile did not preview the draft");
            activate(other);
            if (attached.GetValue(main) != foreign || output().Alternate.Thickness != 18)
                throw new Exception("Unregistered app interrupted the connection");
            activate(live);
            if (prompts != 0 || attached.GetValue(main) != live || weight.Value != 18 ||
                output().Thickness != 13 || !saveLabel.Text.Contains("Other.exe") ||
                store.Load("Other.exe").Alternate.Thickness != 17 || list.SelectedIndex != 2)
                throw new Exception("Auto-connect prompted, lost the draft or used the wrong output");
            var mismatchAccent = accent();
            if ((!SystemParameters.HighContrast && mismatchAccent == dedicatedAccent) ||
                !names(connected, "Offline.exe") || !names(applied, "Offline.exe") ||
                !names(impact, "Offline.exe") || !saveLabel.Text.EndsWith("\u2026") ||
                !names(profileTitle, "Other.exe") || names(profileTitle, "Offline.exe") ||
                !draftShown() ||
                !impact.IsVisible || !impact.Text.Contains("\uC801\uC6A9\uB418\uC9C0 \uC54A\uC2B5\uB2C8\uB2E4"))
                throw new Exception("Connected game, applied profile, edited draft or save impact missing");
            CheckMismatchedShortcuts(main, edit(), output());
            var beforeCrossSave = File.ReadAllText(store.FilePath);
            confirmOnce(MessageBoxResult.Cancel, save);
            if (!dirty() || weight.Value != 18 || attached.GetValue(main) != live || output().Thickness != 13 ||
                File.ReadAllText(store.FilePath) != beforeCrossSave || banner.IsVisible)
                throw new Exception("Cancelled cross-game save changed the draft, output, file or error state");
            confirmOnce(MessageBoxResult.Yes, save);
            if (store.Load("Other.exe").Alternate.Thickness != 18 || store.Load("Offline.exe").Thickness != 13 ||
                attached.GetValue(main) != live || output().Thickness != 13)
                throw new Exception("Cross-game save wrote the active game or disconnected it");
            Click(main, "OpenTarget");
            int probes = 0;
            Func<IntPtr> stale = () => ++probes == 1 ? chosen : IntPtr.Zero;
            auto.Invoke(main, new object[] { live, stale });
            if (probes < 2 || attached.GetValue(main) != null || list.SelectedIndex != 2)
                throw new Exception("Stale activation attached");
            activate(live);
            if (attached.GetValue(main) != live || list.SelectedIndex != 1 || weight.Value != 13 ||
                connect.Visibility != Visibility.Visible || prompts != 0)
                throw new Exception("Missing auto connection to registered game");
            list.SelectedIndex = 2;
            if (attached.GetValue(main) != live || output().Thickness != 13 || weight.Value != 6)
                throw new Exception("Manual editing detached or changed the active game");
            activate(live);
            if (attached.GetValue(main) != live || list.SelectedIndex != 1 || weight.Value != 13 || prompts != 0)
                throw new Exception("Reactivating the same HWND did not restore the clean editor");
            Console.WriteLine("PASS automatic connection, stale focus, editor protection and same-window reactivation");

            // AC-039/043. Pausing discovery must not suspend following an existing
            // connection. Exercise the real dispatcher path without taking focus.
            var pause = main.GetType().GetField("pauseDetection", fields);
            var probe = main.GetType().GetField("activationWindow", fields);
            var cached = main.GetType().GetField("observedWindow", fields);
            var originalProbe = probe.GetValue(main);
            try
            {
                list.SelectedIndex = 2;
                pause.SetValue(main, true);
                probe.SetValue(main, active);
                cached.SetValue(main, IntPtr.Zero);
                activate(foreign);
                if (attached.GetValue(main) != live || list.SelectedIndex != 2)
                    throw new Exception("Paused detection attached a new game");
                chosen = new WindowInteropHelper(main).Handle;
                main.GetType().GetMethod("ObserveWindow", fields).Invoke(main, new object[] { chosen });
                Idle();
                if (attached.GetValue(main) != live || list.SelectedIndex != 1 || weight.Value != 13 || prompts != 0)
                    throw new Exception("Paused discovery stopped tracking the connected game");
            }
            finally
            {
                pause.SetValue(main, false);
                probe.SetValue(main, originalProbe);
                cached.SetValue(main, IntPtr.Zero);
            }
            Console.WriteLine("PASS follow existing game while automatic discovery is paused");

            // AC-039. Retain the live game on a sharing violation. Force only
            // the retry deadline, not the outcome of the file read or the focus check.
            var retry = main.GetType().GetField("retryTarget", fields);
            var due = main.GetType().GetField("retryDue", fields);
            var observe = main.GetType().GetMethod("ObserveWindow", fields);
            Action tick = () =>
            {
                due.SetValue(main, 0L);
                observe.Invoke(main, new object[] { chosen });
                Idle();
            };
            try
            {
                probe.SetValue(main, active);
                weight.Value = 14;
                using (File.Open(store.FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    activate(foreign);
                    cached.SetValue(main, chosen);
                    due.SetValue(main, long.MaxValue);
                    observe.Invoke(main, new object[] { chosen });
                    if (retry.GetValue(main) != foreign || attached.GetValue(main) != live ||
                        (bool)main.GetType().GetField("activationQueued", fields).GetValue(main))
                        throw new Exception("Missing lock backoff or changed connection");
                }
                tick();
                if (attached.GetValue(main) != foreign || output().Thickness != 6 ||
                    edit().Thickness != 14 || retry.GetValue(main) != null || prompts != 0)
                    throw new Exception("Unlock did not retry with the original draft");
                activate(live);
                using (File.Open(store.FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    activate(foreign);
                    if (retry.GetValue(main) != foreign) throw new Exception("Missing second retry");
                }
                store.SetDetection("Other.exe", false);
                tick();
                if (retry.GetValue(main) != null || attached.GetValue(main) != live)
                    throw new Exception("Retry ignored removed registration");
                store.SetDetection("Other.exe", true);
                using (File.Open(store.FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    activate(foreign);
                    for (int n = 0; n < 4; ++n) tick();
                    if (retry.GetValue(main) != null || attached.GetValue(main) != live)
                        throw new Exception("Persistent lock was not bounded");
                    activate(foreign);
                }
                chosen = new WindowInteropHelper(main).Handle;
                tick();
                if (attached.GetValue(main) != live || retry.GetValue(main) != null || weight.Value != 14)
                    throw new Exception("Stale retry survived foreground change");
                Click(main, "RevertProfile");
            }
            finally
            {
                probe.SetValue(main, originalProbe);
                cached.SetValue(main, IntPtr.Zero);
            }
            Console.WriteLine("PASS bounded busy file retry, stale focus and registration revalidation");

            second.Show();
            var sibling = WindowRow(rowType, "Offline.exe", second);
            weight.Value = 15;
            activate(sibling);
            if (attached.GetValue(main) != sibling || weight.Value != 15 || list.SelectedIndex != 1 || prompts != 0)
                throw new Exception("Same EXE activation lost unsaved values");
            Click(main, "SaveProfile");
            if (prompts != 0 || attached.GetValue(main) != sibling || store.Load("Offline.exe").Thickness != 15)
                throw new Exception("Connected save detached");
            // AC-036/043. Reproduce a tracking tick during the modal save question.
            var originalPrompt = prompt.GetValue(main);
            int duringSwitch = 0;
            weight.Value = 16;
            prompt.SetValue(main, new Func<MessageBoxResult>(() =>
            {
                if (++duringSwitch > 1) return MessageBoxResult.No;
                second.Close();
                main.GetType().GetMethod("Track", fields).Invoke(main, null);
                return MessageBoxResult.Cancel;
            }));
            list.SelectedIndex = 2;
            prompt.SetValue(main, originalPrompt);
            if (duringSwitch != 1 || attached.GetValue(main) != null || list.SelectedIndex != 1 ||
                weight.Value != 16 || store.Load("Offline.exe").Thickness != 15)
                throw new Exception("Game exit reentered selection or lost edits on cancel");
            Click(main, "RevertProfile");
            Console.WriteLine("PASS game exits inside save question without reentrant selection");
            Console.WriteLine("PASS same EXE activation, connected save and game exit");
            // AC-035, AC-040. Work on a saved game without changing the active target or snapshot.
            var tools = (Button)main.FindName("ImportButton");
            if (!tools.IsEnabled) throw new Exception("Import disabled");
            var dialog = new ImportSettings(store, "Offline.exe");
            var sources = (ComboBox)dialog.FindName("Sources");
            if (sources.Items.Count != 2 || dialog.SourceProfile == null || dialog.SourceProfile.Game != "Default" ||
                ((CheckBox)dialog.FindName("Offset")).IsChecked != false)
                throw new Exception("Import source list or default offset");
            sources.SelectedIndex = 1;
            if (dialog.SourceProfile.Game != "Other.exe") throw new Exception("Wrong copy source");
            var applyImport = main.GetType().GetMethod("ApplyImport", fields);
            applyImport.Invoke(main, new object[] { dialog.SourceProfile, SettingSections.Primary });
            dialog.Close();
            if (weight.Value != 6 || list.SelectedIndex != 1 || store.Load("Offline.exe").Thickness != 15 ||
                !(bool)main.GetType().GetProperty("HasChanges", fields).GetValue(main, null))
                throw new Exception("Copy changed wrong target, saved early or bypassed dirty guard");
            main.GetType().GetMethod("ApplyReset", fields).Invoke(main, new object[] { "Primary" });
            if (weight.Value != 2 || list.SelectedIndex != 1 || store.Load("Other.exe").Thickness != 6)
                throw new Exception("Primary reset changed unrelated profile");
            Click(main, "SaveProfile");
            Console.WriteLine("PASS selective profile import and unsaved section reset");
            // AC-039/040. Removing an override must leave detection and the current HWND intact.
            activate(live);
            main.GetType().GetMethod("RemoveOverride", fields).Invoke(main, null);
            games.SelectedItem = "Offline.exe";
            if (games.SelectedIndex < 0 || detect.IsChecked != true || attached.GetValue(main) != live ||
                list.SelectedIndex != 0 || edit().Game != "Default" || output().Game != "Default" ||
                ((System.Windows.Data.CollectionViewGroup)list.Items.Groups[0]).ItemCount != 2 ||
                store.SavedGames().Length != 1 || store.Games().Length != 2)
                throw new Exception("Deleting an override must keep detection and switch to Default");
            // AC-005/026. Exercise mouse decoding directly without OS input injection.
            var raw = main.GetType().GetField("input", fields).GetValue(main);
            var dispatch = raw.GetType().GetMethod("DispatchMouse", fields);
            var idle = main.GetType().GetField("idleHidden", fields);
            var mask = main.GetType().GetField("overlayHiddenByTray", fields);
            var setIdle = main.GetType().GetMethod("SetIdleHidden", fields);
            var host = (OverlayCrosshair)main.GetType().GetField("overlay", fields).GetValue(main);
            var reticle = (Reticle)host.FindName("Sight");
            mask.SetValue(main, true);
            foreach (int flags in new[] { 0, 0x400, 0x800 })
            {
                setIdle.Invoke(main, new object[] { true });
                dispatch.Invoke(raw, new object[] { flags, flags == 0 ? 1 : 0, 0, false, 0L });
                if ((bool)idle.GetValue(main) || reticle.Visibility != Visibility.Hidden)
                    throw new Exception("Motion/wheel should remove only the idle mask");
            }
            var focus = main.GetType().GetField("focused", fields);
            var priorFocus = focus.GetValue(main);
            focus.SetValue(main, true);
            var gate = main.GetType().GetProperty("CanRecordChange", fields);
            if ((bool)gate.GetValue(main, null)) throw new Exception("Tray hidden sample accepted");
            mask.SetValue(main, false);
            main.GetType().GetMethod("UpdateVisibility", fields).Invoke(main, null);
            if (!(bool)gate.GetValue(main, null)) throw new Exception("Visible sample rejected");
            var batch = (LatencyStats)main.GetType().GetProperty("CurrentBatch", fields).GetValue(main, null);
            int samples = batch.Count;
            setIdle.Invoke(main, new object[] { true });
            dispatch.Invoke(raw, new object[] { 0x400, 0, 0, false, System.Diagnostics.Stopwatch.GetTimestamp() });
            dispatch.Invoke(raw, new object[] { 0, 1, 0, false, System.Diagnostics.Stopwatch.GetTimestamp() });
            if (batch.Count != samples + 1) throw new Exception("Expected only the visible idle wake sample");
            var keyHandler = main.GetType().GetMethod("OnKey", fields);
            var activeInput = (InputState)main.GetType().GetField("state", fields).GetValue(main);
            activeInput.Toggle();
            setIdle.Invoke(main, new object[] { true });
            keyHandler.Invoke(main, new object[] { 75, false, System.Diagnostics.Stopwatch.GetTimestamp() });
            if ((bool)idle.GetValue(main) || reticle.Visibility != Visibility.Hidden || batch.Count != samples + 1)
                throw new Exception("Key wake cleared manual hide or counted a masked change");
            activeInput.Toggle();
            setIdle.Invoke(main, new object[] { true });
            keyHandler.Invoke(main, new object[] { 75, false, System.Diagnostics.Stopwatch.GetTimestamp() });
            if (batch.Count != samples + 2 || reticle.Visibility != Visibility.Visible)
                throw new Exception("Key wake did not record a single visible change");
            var processGame = main.GetType().GetMethod("ProcessGameButtons", fields);
            var refreshSight = main.GetType().GetMethod("UpdateVisibility", fields);
            var previousRight = output().RightAction;
            bool previousHide = output().HideWhenUnfocused;
            focus.SetValue(main, false);
            output().RightAction = InputAction.HoldHide;
            int initialSamples = batch.Count;
            foreach (bool hidden in new[] { true, false })
            {
                output().HideWhenUnfocused = hidden;
                activeInput.Resume(4);
                refreshSight.Invoke(main, null);
                if (reticle.Visibility != Visibility.Hidden) throw new Exception("Hold did not hide");
                foreach (int flags in new[] { 8, 8, 4 })
                    processGame.Invoke(main, new object[] { flags, System.Diagnostics.Stopwatch.GetTimestamp() });
                if (batch.Count != initialSamples + (hidden ? 0 : 1) ||
                    reticle.Visibility != (hidden ? Visibility.Hidden : Visibility.Visible) ||
                    activeInput.IsPressed(1))
                    throw new Exception("Unfocused release, duplicate or masked change miscounted");
            }
            output().RightAction = previousRight;
            output().HideWhenUnfocused = previousHide;
            focus.SetValue(main, priorFocus);
            refreshSight.Invoke(main, null);
            Console.WriteLine("PASS unfocused release counts one visible change and no masked changes");
            Console.WriteLine("PASS movement, wheel, keyboard idle wake and tray statistics gate");
            // AC-036/042/047. Use the injected confirmation and hide actions without a real tray icon.
            var hide = main.GetType().GetField("hideToTray", fields);
            hide.SetValue(main, new Action(main.Hide));
            var beforeClose = File.ReadAllText(store.FilePath);
            var inherited = weight.Value;
            weight.Value = 16;
            line.Value = "#ZZ";
            length.SetCurrentValue(TextBox.TextProperty, "invalid");
            binding.UpdateSource();
            confirmOnce(MessageBoxResult.Cancel, closeToTray);
            if (!main.IsVisible || !dirty() || weight.Value != 16 || line.Valid || length.Text != "invalid" ||
                attached.GetValue(main) != live || File.ReadAllText(store.FilePath) != beforeClose)
                throw new Exception("Cancelled tray close must keep invalid inputs and the active editor");
            confirmOnce(MessageBoxResult.Yes, closeToTray);
            if (!main.IsVisible || !dirty() || !banner.IsVisible || weight.Value != 16 || line.Valid ||
                length.Text != "invalid" || attached.GetValue(main) != live || File.ReadAllText(store.FilePath) != beforeClose)
                throw new Exception("Failed validation on tray close must keep the editor and original file");
            confirmOnce(MessageBoxResult.No, closeToTray);
            if (main.IsVisible || attached.GetValue(main) != live || weight.Value != inherited ||
                !line.Valid || binding.IsDirty || Validation.GetHasError(length) || length.Text == "invalid" ||
                prompts != 0 || store.SavedGames().Length != 1 || File.ReadAllText(store.FilePath) != beforeClose)
                throw new Exception("Tray close must revert invalid edits without saving or detaching");
            main.Show();
            Idle();
            weight.Value = 17;
            Click(main, "RevertProfile");
            if (!main.IsVisible || attached.GetValue(main) != live || weight.Value != inherited ||
                detect.IsChecked != true || prompts != 0 || File.ReadAllText(store.FilePath) != beforeClose)
                throw new Exception("Revert must leave the editor and detection active");
            hide.SetValue(main, null);
            Console.WriteLine("PASS close to tray and manual revert keep connection and default inheritance");
            Click(main, "OpenTarget");
            if (attached.GetValue(main) != null || list.SelectedIndex != 0)
                throw new Exception("Disconnecting a default-only game changed editor or kept the HWND");

            // AC-039/043. A registered-only game belongs in the running list, never in saved profiles.
            rows = (System.Collections.IList)Activator.CreateInstance(rows.GetType());
            windows = (System.Collections.IList)Activator.CreateInstance(windows.GetType());
            rows.Add(list.Items[0]);
            rows.Add(list.Items[1]);
            var registration = Activator.CreateInstance(rowType, true);
            rowType.GetProperty("Game").SetValue(registration, "Offline.exe", null);
            rowType.GetProperty("HasProfile").SetValue(registration, false, null);
            rowType.GetProperty("Auto").SetValue(registration, true, null);
            rows.Add(registration);
            windows.Add(live);
            main.GetType().GetMethod("BindTargets", fields).Invoke(main, new object[] { rows, windows });
            if (list.Items.Count != 3 || list.Items[2] != live || list.Items.Groups.Count != 2)
                throw new Exception("Missing live detection-only game or duplicate saved row");
            list.SelectedItem = live;
            if (attached.GetValue(main) != null || !action.IsEnabled)
                throw new Exception("Window selection must wait for the Connect button");
            Click(main, "OpenTarget");
            if (attached.GetValue(main) != live || list.SelectedIndex != 0 || edit().Game != "Default")
                throw new Exception("Manual connection did not select Default");

            // AC-031/039. A -> B -> A preserves the modified default and changes only the output.
            weight.Value = 8;
            activate(foreign);
            if (attached.GetValue(main) != foreign || output().Thickness != 6 || edit().Game != "Default" ||
                weight.Value != 8 || prompts != 0 || store.Load("Default").Thickness != 2)
                throw new Exception("Dedicated game replaced or saved a dirty default");
            activate(live);
            if (attached.GetValue(main) != live || output().Thickness != 8 || list.SelectedIndex != 0)
                throw new Exception("Default preview did not resume on game switch");
            if (saveLabel.Text != "\uACF5\uC6A9 \uAE30\uBCF8 \uC124\uC815 \uC800\uC7A5\u2026" || !names(connected, "Offline.exe") ||
                !names(applied, "\uAE30\uBCF8 \uC124\uC815") || !names(profileTitle, "\uAE30\uBCF8 \uC124\uC815") || !draftShown())
                throw new Exception("Shared default or its affected game is unclear");
            var sharedAccent = accent();
            if (!impact.Text.Contains("\uC804\uC6A9 \uD504\uB85C\uD544\uC774 \uC5C6\uB294 \uBAA8\uB4E0 \uAC8C\uC784") ||
                (!SystemParameters.HighContrast && (sharedAccent == dedicatedAccent || sharedAccent == mismatchAccent)))
                throw new Exception("Shared scope must be clear and distinct from dedicated and mismatched editing");
            confirmOnce(MessageBoxResult.Cancel, save);
            if (store.Load("Default").Thickness != 2 || !dirty() || output().Thickness != 8 || banner.IsVisible)
                throw new Exception("Cancelled shared save lost the draft or wrote the file");
            confirmOnce(MessageBoxResult.Yes, save);
            if (store.SavedGames().Length != 1 || store.Load("Default").Thickness != 8 ||
                attached.GetValue(main) != live || store.Load("Other.exe").Thickness != 6)
                throw new Exception("Default save recreated the override or changed another game");

            // AC-047. No prompt for a clean save. Save-and-leave must not ask a
            // second time, even for the shared default. Retry after a locked write.
            save();
            if (dirty() || draftShown() || prompts != 0) throw new Exception("Redundant shared save confirmation");
            weight.Value = 9;
            confirmOnce(MessageBoxResult.Yes, () => list.SelectedIndex = 1);
            if (edit().Game != "Other.exe" || dirty() || store.Load("Default").Thickness != 9 ||
                attached.GetValue(main) != live || output().Thickness != 9)
                throw new Exception("Saving the shared profile before switching changed the wrong target");
            list.SelectedIndex = 0;
            weight.Value = 8;
            var beforeTraySave = File.ReadAllText(store.FilePath);
            hide.SetValue(main, new Action(main.Hide));
            failure = null;
            report.SetValue(main, new Action<string>(message => failure = message));
            try
            {
                using (File.Open(store.FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
                    confirmOnce(MessageBoxResult.Yes, closeToTray);
            }
            finally { report.SetValue(main, originalReport); }
            if (failure == null || !main.IsVisible || !banner.IsVisible || !dirty() || weight.Value != 8 ||
                attached.GetValue(main) != live || File.ReadAllText(store.FilePath) != beforeTraySave)
                throw new Exception("Failed tray save hid the editor, dropped the draft or overwrote the file");
            confirmOnce(MessageBoxResult.Yes, closeToTray);
            if (main.IsVisible || dirty() || store.Load("Default").Thickness != 8 ||
                attached.GetValue(main) != live || output().Thickness != 8)
                throw new Exception("Tray retry did not save the shared profile and hide the editor");
            main.Show();
            Idle();
            closeToTray();
            if (main.IsVisible || prompts != 0) throw new Exception("Clean tray close asked for confirmation");
            main.Show();
            Idle();
            hide.SetValue(main, null);
            Console.WriteLine("PASS shared save, switch and tray close confirm once, retain failed writes and retry");
            activate(foreign);
            if (weight.Value != 6 || edit().Game != "Other.exe" || list.SelectedIndex != 1)
                throw new Exception("Clean editor did not follow the dedicated profile");
            activate(live);
            if (weight.Value != 8 || attached.GetValue(main) != live || list.SelectedIndex != 0 ||
                edit().Game != "Default" || output().Game != "Default" || dirty())
                throw new Exception("Clean editor did not return to the latest default");
            Console.WriteLine("PASS dirty and clean default across games without implicit profile creation");

            // AC-025/043. Switching only the editor is not a game focus transition.
            activate(foreign);
            var liveState = (InputState)main.GetType().GetField("state", fields).GetValue(main);
            liveState.Toggle();
            liveState.ToggleAlternate();
            list.SelectedIndex = 0;
            if (attached.GetValue(main) != foreign || output().Game != "Other.exe" ||
                main.GetType().GetField("state", fields).GetValue(main) != liveState ||
                !liveState.Disabled || !liveState.AlternateActive)
                throw new Exception("Selecting another editor reset live input");
            Click(main, "EditApplied");
            if (list.SelectedIndex != 1 || main.GetType().GetField("state", fields).GetValue(main) != liveState ||
                !liveState.Disabled || !liveState.AlternateActive)
                throw new Exception("Returning to the applied editor reset live input");
            activate(live);
            Console.WriteLine("PASS editor changes preserve active hide and alternate toggles");

            // AC-036/039/046. An invalid ADS edit alone must pin the editor even
            // though its effective value is identical to the saved snapshot.
            var beforeAds = store.Load("Other.exe", true);
            var adsSetup = store.Load("Other.exe", true);
            adsSetup.RightAction = InputAction.HoldAlternate;
            adsSetup.AlternateDelayMs[1] = 200;
            store.Save(adsSetup);
            activate(foreign);
            var ads = ((TextBox[])main.GetType().GetField("delayFields", fields).GetValue(main))[1];
            Func<InputState> currentInput = () => (InputState)main.GetType().GetField("state", fields).GetValue(main);
            var adsBytes = File.ReadAllBytes(store.FilePath);
            Func<bool> adsUnchanged = () => System.Linq.Enumerable.SequenceEqual(adsBytes, File.ReadAllBytes(store.FilePath));
            if (dirty() || ads.Text != "200" || output().DelayMs(1) != 200)
                throw new Exception("Missing saved ADS delay");
            ads.Text = "150";
            ads.Text = "1500";
            ads.RaiseEvent(new System.Windows.Input.KeyboardFocusChangedEventArgs(
                System.Windows.Input.Keyboard.PrimaryDevice, Environment.TickCount, ads, weight)
                { RoutedEvent = System.Windows.Input.Keyboard.LostKeyboardFocusEvent });
            if (!dirty() || ads.Text != "1500" || edit().DelayMs(1) != 200)
                throw new Exception("Focus loss erased invalid ADS text or applied a numeric prefix");
            currentInput().Toggle();
            currentInput().ToggleAlternate();
            activate(live);
            if (attached.GetValue(main) != live || output().Game != "Default" || output().DelayMs(1) != 0 ||
                edit().Game != "Other.exe" || ads.Text != "1500" || prompts != 0)
                throw new Exception("Invalid ADS edit blocked the game switch or followed the output");
            activate(foreign);
            if (attached.GetValue(main) != foreign || ads.Text != "1500" || output().DelayMs(1) != 200 ||
                currentInput().Disabled || currentInput().AlternateSelected)
                throw new Exception("Game return must retain ADS text and effective delay but reset toggles");
            currentInput().SyncButtons(0);
            currentInput().Buttons(4, 1000);
            if (currentInput().NextEntry.Delay != 200)
                throw new Exception("Live ADS used the invalid draft instead of the previous delay");
            currentInput().Buttons(8, 1001);
            weight.Value = 7; // Ensure a mistaken save would change the file.
            Click(main, "SaveProfile");
            var adsMessage = failureDetail();
            CheckSaveLayout(main, banner);
            if (!draftShown() || !draft.Text.Contains("\uC785\uB825 \uC624\uB958") || prompts != 0 ||
                !adsUnchanged() || !dirty() || ads.Text != "1500" || weight.Value != 7 ||
                !adsMessage.Contains("1000") || !adsMessage.Contains("200"))
                throw new Exception("Invalid ADS must block saving other edits without discarding them");
            currentInput().Toggle();
            currentInput().ToggleAlternate();
            if (!currentInput().Disabled || !currentInput().AlternateSelected)
                throw new Exception("Expected both toggles before reverting the changed profile");
            Click(main, "RevertProfile");
            if (!main.IsVisible || attached.GetValue(main) != foreign || dirty() || weight.Value != 6 ||
                ads.Text != "200" || output().DelayMs(1) != 200 || !adsUnchanged() ||
                currentInput().Disabled || currentInput().AlternateSelected || banner.Visibility != Visibility.Collapsed)
                throw new Exception("Reverting changed settings must restore ADS and reset toggles");
            Console.WriteLine("PASS invalid ADS survives game switches, blocks save and reverts with changed settings");

            // AC-036/042/046. Close only to the injected tray action, then
            // verify that a corrected value really reaches the private store.
            ads.Text = "";
            if (!dirty() || output().DelayMs(1) != 200) throw new Exception("Empty ADS edit ignored");
            var adsHide = hide.GetValue(main);
            try
            {
                hide.SetValue(main, new Action(main.Hide));
                confirmOnce(MessageBoxResult.No, closeToTray);
                if (main.IsVisible || attached.GetValue(main) != foreign || dirty() || ads.Text != "200" ||
                    output().DelayMs(1) != 200 || !adsUnchanged() || prompts != 0)
                    throw new Exception("Tray close must discard the empty ADS edit without saving");
                main.Show();
                Idle();
            }
            finally { hide.SetValue(main, adsHide); }
            ads.Text = "bad";
            Click(main, "SaveProfile");
            if (!failureDetail().Contains("1000") || !adsUnchanged())
                throw new Exception("Missing ADS save failure before correction");
            ads.Text = "375";
            if (failureDetail().Contains("1000") || !adsUnchanged())
                throw new Exception("Correction must retire the old error without an implicit save");
            Click(main, "SaveProfile");
            if (dirty() || output().DelayMs(1) != 375 || store.Load("Other.exe", true).DelayMs(1) != 375 ||
                attached.GetValue(main) != foreign || prompts != 0 || banner.Visibility != Visibility.Collapsed)
                throw new Exception("Corrected ADS delay did not save to its own game");
            Console.WriteLine("PASS ADS save failure clears on revert and successful save");
            activate(live);
            store.Save(beforeAds);
            Console.WriteLine("PASS tray close discards invalid ADS and corrected delay saves");

            // AC-031/036. Creation itself must be unsaved, even before changing a value.
            games.SelectedItem = "Offline.exe";
            if (!((Button)main.FindName("CreateProfile")).IsEnabled) throw new Exception("Cannot create override");
            Click(main, "CreateProfile");
            if (!draftShown() || !saveLabel.Text.Contains("\uC0C8 \uC804\uC6A9") || saveLabel.Text.EndsWith("\u2026") ||
                !dirty() || edit().Game != "Offline.exe" || weight.Value != 8 ||
                store.SavedGames().Length != 1 || attached.GetValue(main) != live)
                throw new Exception("Expected an unsaved explicit copy of Default");
            Click(main, "RevertProfile");
            if (dirty() || list.SelectedIndex != 0 || edit().Game != "Default" || output().Game != "Default" ||
                attached.GetValue(main) != live || store.SavedGames().Length != 1)
                throw new Exception("Reverting the draft saved an override or lost the default connection");

            // AC-036/042. Both discard paths must use the original Default snapshot
            // even when the private test store cannot be read during the dispatcher callback.
            var originalBytes = File.ReadAllBytes(store.FilePath);
            var originalHide = hide.GetValue(main);
            var originalHandle = new WindowInteropHelper(main).Handle;
            try
            {
                hide.SetValue(main, new Action(main.Hide));
                foreach (bool viaTray in new[] { false, true })
                {
                    games.SelectedItem = "Offline.exe";
                    Click(main, "CreateProfile");
                    weight.Value = 14;
                    if (!dirty() || edit().Game != "Offline.exe" || output().Thickness != 14)
                        throw new Exception("Missing active draft before locking the test store");
                    using (File.Open(store.FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
                    {
                        if (viaTray) confirmOnce(MessageBoxResult.No, closeToTray);
                        else Click(main, "RevertProfile");
                        Idle();
                        bool expectedVisible = !viaTray;
                        if (main.IsVisible != expectedVisible || new WindowInteropHelper(main).Handle != originalHandle ||
                            attached.GetValue(main) != live || dirty() || prompts != 0 || list.SelectedIndex != 0 ||
                            edit().Game != "Default" || output().Game != "Default" ||
                            weight.Value != 8 || output().Thickness != 8)
                            throw new Exception("Locked draft discard failed via " + (viaTray ? "tray close" : "Revert"));
                    }
                    if (viaTray)
                    {
                        main.Show();
                        Idle();
                    }
                    if (!main.IsVisible || attached.GetValue(main) != live || dirty() || edit().Game != "Default" ||
                        output().Thickness != 8 || store.SavedGames().Length != 1 ||
                        !System.Linq.Enumerable.SequenceEqual(originalBytes, File.ReadAllBytes(store.FilePath)))
                        throw new Exception("Locked draft discard changed the store or lost the session");
                }
            }
            finally { hide.SetValue(main, originalHide); }
            Console.WriteLine("PASS locked draft revert and tray close restore Default without saving or disconnecting");

            games.SelectedItem = "Offline.exe";
            Click(main, "CreateProfile");
            weight.Value = 12;
            if (output().Thickness != 12 || store.Load("Default").Thickness != 8 || store.SavedGames().Length != 1)
                throw new Exception("Draft must preview on its own game without saving");
            Click(main, "SaveProfile");
            if (prompts != 0 || dirty() || store.SavedGames().Length != 2 || store.Load("Offline.exe", true).Thickness != 12 ||
                store.Load("Default").Thickness != 8 || attached.GetValue(main) != live || output().Thickness != 12 ||
                store.LoadDetected("Offline.exe") == null)
                throw new Exception("Saving the dedicated profile changed Default, detection or connection");

            // AC-039/043. Managing detection must not select an editor or disconnect a game.
            list.SelectedIndex = 0;
            games.SelectedItem = "Other.exe";
            games.SelectedItem = "Offline.exe";
            if (detect.IsChecked != true || edit().Game != "Default" || output().Thickness != 12)
                throw new Exception("Selecting a detection rule switched the editor or output");
            detect.IsChecked = false;
            detect.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (store.LoadDetected("Offline.exe") != null || store.LoadDetected("Other.exe") == null ||
                attached.GetValue(main) != live || output().Thickness != 12 || list.SelectedIndex != 0)
                throw new Exception("Detection change affected the editor, current connection or wrong rule");
            Click(main, "OpenTarget");
            activate(live);
            if (attached.GetValue(main) != null || weight.Value != 8 || store.Load("Offline.exe", true).Thickness != 12)
                throw new Exception("Disabling detection changed saved value or still auto-connected");
            // AC-039. A settings update can outlive the in-memory detection list.
            store.SetDetection("Offline.exe", true);
            Click(main, "RefreshTargets");
            store.SetDetection("Offline.exe", false);
            activate(live);
            if (attached.GetValue(main) != null || weight.Value != 8 || list.SelectedIndex != 0)
                throw new Exception("Stale detection cache bypassed current registration");
            Console.WriteLine("PASS default inheritance and independent auto detection");
            // AC-021/036. A clean default map may be in a different XML order.
            var applyKeys = main.GetType().GetMethod("ApplyShortcuts", fields);
            applyKeys.Invoke(main, new object[] { new ShortcutBindings(null).ToArray() });
            if ((bool)main.GetType().GetProperty("HasChanges", fields).GetValue(main, null))
                throw new Exception("Shortcut sorting alone dirtied the profile");
            Console.WriteLine("PASS unchanged shortcut map keeps editor clean");
            // AC-021. The shortcut editor edits a private draft.
            var keyDraft = new Shortcut[] { new Shortcut(75, InputAction.ToggleHide, 3) };
            var labels = (string[])main.GetType().GetField("ActionNames",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetValue(null);
            var keys = new ShortcutEditor("Game.exe", keyDraft, labels);
            ((ListBox)keys.FindName("BindingsList")).SelectedIndex = 0;
            if (((TextBox)keys.FindName("Capture")).Text != "Ctrl+Shift+K") throw new Exception("Key label");
            Click(keys, "DeleteButton");
            if (keys.Result.Length != 0 || keyDraft[0].Key != 75) throw new Exception("Keyboard draft");
            keys.Close();
            Console.WriteLine("PASS keyboard unassign without modifying source");
            // AC-036. Invalid target text cannot leak to the next profile, even
            // when setting the slider to its saved value raises no change event.
            ((ComboBox)main.FindName("Mode")).SelectedIndex = 0;
            var previousLength = arm.Value;
            length.SetCurrentValue(TextBox.TextProperty, "bad");
            binding.UpdateSource();
            if (!Validation.GetHasError(length)) throw new Exception("Expected invalid length");
            confirmOnce(MessageBoxResult.No, () => list.SelectedIndex = 1);
            if (list.SelectedIndex != 1 || arm.Value != previousLength || binding.IsDirty ||
                Validation.GetHasError(length) || length.Text == "bad" || prompts != 0)
                throw new Exception("Discarded invalid text leaked across profiles");
            Console.WriteLine("PASS discard invalid text across equal lengths");
            main.Close();
            if (main.IsVisible || prompts != 0) throw new Exception("Redundant prompt on clean close");
            Console.WriteLine("PASS discard, cancel, invalid save, save before switch and clean close");
        }
        finally
        {
            if (second.IsVisible) second.Close();
            otherGame.Close();
            guest.Close();
            Directory.Delete(root, true);
        }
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
        // AC-041, AC-042: a test host must never register login or hide the app.
        if (((StackPanel)main.FindName("StartupPanel")).IsEnabled || !main.IsVisible)
            throw new Exception("Smoke host must not initialize desktop integration");
        Console.WriteLine("PASS isolated login and tray preferences in test host");
        // AC-044: compare the EXE resource and actual CI run against the title.
        string file = typeof(ECO_MainGUI).Assembly.Location;
        var info = System.Diagnostics.FileVersionInfo.GetVersionInfo(file);
        string version = info.ProductVersion;
        if (info.FileVersion != version + ".0" ||
            typeof(ECO_MainGUI).Assembly.GetName().Version.ToString() != info.FileVersion)
            throw new Exception("Product, file and assembly versions disagree");
        string expected = "\uB85C\uCEEC \uBE4C\uB4DC";
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true")
        {
            expected = "\uBE4C\uB4DC #" + Environment.GetEnvironmentVariable("GITHUB_RUN_NUMBER")
                + "." + Environment.GetEnvironmentVariable("GITHUB_RUN_ATTEMPT") + " \u00b7 "
                + Environment.GetEnvironmentVariable("GITHUB_SHA").Substring(0, 7);
        }
        if (String.IsNullOrEmpty(version) || !main.Title.EndsWith("v" + version + " \u00b7 " + expected, StringComparison.Ordinal))
            throw new Exception("Incorrect window title: " + main.Title);
        Console.WriteLine("PASS launch version and build identity: " + main.Title);

        CheckIcons(main, file);
        StationaryReticle();
        Layout(main);
        var mode = (ComboBox)main.FindName("Mode");
        var arm = (Slider)main.FindName("Arm");
        mode.SelectedIndex = 0;
        arm.Value = 77;
        if (!arm.IsEnabled || ((Slider)main.FindName("Weight")).Value != 2)
            throw new Exception("Length changed thickness");
        mode.SelectedIndex = 2;
        if (arm.IsEnabled) throw new Exception("Monitor reach");
        Console.WriteLine("PASS independent UI controls");

        var fields = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var state = (InputState)main.GetType().GetField("state", fields).GetValue(main);
        state.SyncButtons(0);
        var settings = (OverlayConfig)main.GetType().GetField("config", fields).GetValue(main);
        PositionKeys(main, settings, state);
        // AC-016, AC-020, AC-022: the right-button menu includes the legacy hold behavior.
        var mouse = (ComboBox[])main.GetType().GetField("mouseMenus", fields).GetValue(main);
        var hide = mouse[1];
        if (hide.SelectedIndex != 1 || hide.Items.Count != 3) throw new Exception("Right-click default");
        state.Buttons(4);
        hide.SelectedIndex = 0;
        if (!state.Visible || settings.HideOnRightClick) throw new Exception("Disable right-click hiding");
        hide.SelectedIndex = 1;
        if (state.Visible || !settings.HideOnRightClick) throw new Exception("Enable right-click hiding");
        state.Buttons(8);
        Console.WriteLine("PASS live right-click mapping and default");
        var enable = (CheckBox)main.FindName("EnableAlternate");
        var choice = (ComboBox)main.FindName("EditorChoice");
        var gap = (Slider)main.FindName("Gap");
        var size = (Slider)main.FindName("Dot");
        enable.IsChecked = true;
        if (choice.SelectedIndex != 1 || hide.Items.Count != 5 || size.Value != 4)
            throw new Exception("Alternate not available");
        size.Value = 0;
        gap.Value = 20;
        hide.SelectedIndex = 3;
        choice.SelectedIndex = 0;
        if (size.Value != 4 || gap.Value != 6 || settings.Alternate.Gap != 20 ||
            settings.Alternate.DotSize != 0 || settings.RightAction != InputAction.HoldAlternate)
            throw new Exception("Preset isolation");
        state.Buttons(4);
        if (!state.AlternateActive || !state.Visible) throw new Exception("Alternate hold");
        state.Buttons(8);
        if (state.AlternateActive) throw new Exception("Return to primary");
        hide.SelectedIndex = 1;
        enable.IsChecked = false;
        Console.WriteLine("PASS independent preset editing and right-button hold");

        var pages = (TabControl)main.FindName("Pages");
        pages.SelectedIndex = 1;
        var setTrial = main.GetType().GetMethod("SetTestMode", fields);
        setTrial.Invoke(main, new object[] { true });
        var inputTrial = main.GetType().GetMethod("TrialButtons", fields);
        var trial = (LatencyStats)main.GetType().GetField("trial", fields).GetValue(main);
        var preview = (Reticle)main.FindName("Preview");
        var trialState = (InputState)main.GetType().GetField("testing", fields).GetValue(main);
        trialState.SyncButtons(0);
        foreach (int flags in new[] { 4, 4, 64, 8 })
            inputTrial.Invoke(main, new object[] { flags, System.Diagnostics.Stopwatch.GetTimestamp() });
        if (preview.Visibility != Visibility.Hidden || trial.Count != 1 || !state.Visible)
            throw new Exception("Trial hide priority or sample isolation");
        inputTrial.Invoke(main, new object[] { 128, System.Diagnostics.Stopwatch.GetTimestamp() });
        Click(main, "ReadStats");
        if (trial.Count != 2 || preview.Visibility != Visibility.Visible ||
            !((TextBlock)main.FindName("StatsText")).Text.Contains("p99.99"))
            throw new Exception("Missing input report");
        Click(main, "ClearStats");
        pages.SelectedIndex = 0;
        if (trial.Count != 0 || !((ComboBox)main.FindName("Condition")).IsEnabled)
            throw new Exception("Trial reset or tab exit");
        Console.WriteLine("PASS isolated offline input and latency summary");

        // AC-046: drive the real controls and use deterministic expiry instead of Sleep.
        enable.IsChecked = true;
        choice.SelectedIndex = 0;
        pages.SelectedIndex = 1;
        hide.SelectedIndex = 3;
        var delay = ((TextBox[])main.GetType().GetField("delayFields", fields).GetValue(main))[1];
        if (((StackPanel)delay.Parent).Visibility != Visibility.Visible || delay.Text != "0")
            throw new Exception("Missing per-button delay field");
        delay.Text = "120";
        delay.Text = "1200";
        if (settings.DelayMs(1) != 0) throw new Exception("Partial invalid delay saved");
        delay.Text = "200";
        if (settings.DelayMs(1) != 200 || settings.DelayMs(3) != 0) throw new Exception("Independent delay edits");
        // AC-036/046. Drive the same lost-focus handler without relying on OS keyboard focus.
        var showDelay = main.GetType().GetMethod("ShowDelay", fields);
        showDelay.Invoke(main, new object[] { 1 });
        foreach (var bad in new[] { "", "-1", "x", "1001", "10000", "2.5", "1500" })
        {
            delay.Text = "150";
            delay.Text = bad;
            showDelay.Invoke(main, new object[] { 1 });
            if (delay.Text != bad || settings.DelayMs(1) != 200 || delay.BorderBrush != Brushes.Firebrick)
                throw new Exception("Invalid ADS delay erased or applied");
        }
        hide.SelectedIndex = 0;
        enable.IsChecked = false;
        if (hide.SelectedIndex != 3 || !settings.UseAlternate || delay.Text != "1500")
            throw new Exception("Hidden delay error");
        var delays = ((TextBox[])main.GetType().GetField("delayFields", fields).GetValue(main));
        int previousAction = mouse[3].SelectedIndex;
        mouse[3].SelectedIndex = 3;
        delays[3].Text = "abc";
        delay.Text = "1000";
        if (settings.DelayMs(1) != 1000 || settings.DelayMs(3) != 0 || delays[3].Text != "abc" ||
            !(bool)main.GetType().GetProperty("InvalidDelay", fields).GetValue(main, null))
            throw new Exception("Independent invalid delay fields");
        delays[3].Text = "0";
        mouse[3].SelectedIndex = previousAction;
        delay.Text = "200";
        if ((bool)main.GetType().GetProperty("InvalidDelay", fields).GetValue(main, null))
            throw new Exception("Valid delay failed to clear errors");
        Console.WriteLine("PASS ADS invalid text, fallback, protected controls, independent corrections and bounds");
        setTrial.Invoke(main, new object[] { true });
        trialState = (InputState)main.GetType().GetField("testing", fields).GetValue(main);
        trialState.SyncButtons(0);
        var timer = (DispatcherTimer)main.GetType().GetField("entryTimer", fields).GetValue(main);
        var complete = main.GetType().GetMethod("CompleteEntry", fields);
        long press = System.Diagnostics.Stopwatch.GetTimestamp();
        inputTrial.Invoke(main, new object[] { 4, press });
        if (trialState.AlternateActive || !timer.IsEnabled || trial.Count != 0) throw new Exception("Entry timer");
        inputTrial.Invoke(main, new object[] { 8, press + 1 });
        if (timer.IsEnabled || trial.Count != 0) throw new Exception("Short hold cancelled");
        hide.SelectedIndex = 4;
        inputTrial.Invoke(main, new object[] { 4, press });
        inputTrial.Invoke(main, new object[] { 8, press + 1 });
        inputTrial.Invoke(main, new object[] { 4, press + 2 });
        inputTrial.Invoke(main, new object[] { 8, press + 3 });
        if (timer.IsEnabled || trial.Count != 0) throw new Exception("Toggle cancelled");
        inputTrial.Invoke(main, new object[] { 4, System.Diagnostics.Stopwatch.GetTimestamp() });
        inputTrial.Invoke(main, new object[] { 8, System.Diagnostics.Stopwatch.GetTimestamp() });
        long deadline = trialState.NextEntry.Due;
        complete.Invoke(main, new object[] { deadline - 1 });
        if (trialState.AlternateActive) throw new Exception("Early switch");
        complete.Invoke(main, new object[] { deadline });
        if (!trialState.AlternateActive || timer.IsEnabled) throw new Exception("Delayed switch");
        inputTrial.Invoke(main, new object[] { 4, System.Diagnostics.Stopwatch.GetTimestamp() });
        if (trialState.AlternateActive || timer.IsEnabled) throw new Exception("Immediate return");
        inputTrial.Invoke(main, new object[] { 8, System.Diagnostics.Stopwatch.GetTimestamp() });
        inputTrial.Invoke(main, new object[] { 4, System.Diagnostics.Stopwatch.GetTimestamp() });
        if (!timer.IsEnabled) throw new Exception("Pending on trial exit");
        pages.SelectedIndex = 0;
        if (timer.IsEnabled) throw new Exception("Stale trial timer");
        hide.SelectedIndex = 1;
        if (((StackPanel)delay.Parent).Visibility != Visibility.Collapsed) throw new Exception("Delay on hide");
        enable.IsChecked = false;
        Console.WriteLine("PASS ADS fields, hold and toggle cancellation, synthetic expiry, exit and teardown");

        var kind = (ComboBox)main.FindName("DotKind");
        var aa = (CheckBox)main.FindName("DotAA");
        kind.SelectedIndex = 3;
        if (aa.IsChecked != true || settings.DotAntialias.HasValue) throw new Exception("AA defaults");
        aa.IsChecked = false;
        aa.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
        kind.SelectedIndex = 1;
        if (settings.EffectiveAA || aa.IsChecked != false) throw new Exception("AA override");
        kind.SelectedIndex = 0;
        Console.WriteLine("PASS AA controls");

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
        // AC-010: live color linking, independent dimensions, edit lock and restoration.
        var link = (CheckBox)main.FindName("LinkDotColors");
        if (link.IsChecked != false || dot.Value != "#000000" || !dot.IsEnabled || !rim.IsEnabled)
            throw new Exception("Independent color defaults");
        link.IsChecked = true;
        if (dot.IsEnabled || rim.IsEnabled || dot.Value != line.Value || rim.Value != edge.Value)
            throw new Exception("Linked controls");
        line.Value = "#123456";
        edge.Value = "#789ABC";
        if (dot.Value != line.Value || rim.Value != edge.Value || settings.DotColor != "#000000" ||
            settings.DotOutlineColor != "#ABCDEF" || !settings.LinkDotColors)
            throw new Exception("Lost stored colors when changing linked colors");
        line.Value = "#AABB11";
        edge.Value = "#002233";
        lineOutline.IsChecked = false;
        if (dot.Value != "#AABB11" || rim.Value != "#002233" || !settings.ShowDotOutline ||
            settings.DotOutlineThickness != 3 || settings.OutlineThickness != 1)
            throw new Exception("Color link must not affect outline size or visibility");
        link.IsChecked = false;
        if (settings.LinkDotColors || !dot.IsEnabled || !rim.IsEnabled ||
            dot.Value != "#000000" || rim.Value != "#ABCDEF" || line.Value != "#AABB11")
            throw new Exception("Independent colors not restored");
        dot.Value = "#GG";
        if (link.IsEnabled) throw new Exception("Incomplete HEX must not be replaced");
        dot.Value = "#000000";
        Console.WriteLine("PASS live color link, lock, restoration and validation");

        var overlay = new OverlayCrosshair();
        var sight = (Reticle)overlay.FindName("Sight");
        var config = new OverlayConfig { LegacyOpacity = 1 };
        sight.Apply(config);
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
        // AC-010: the actual raster follows the two line colors even when all arms are off.
        config.LinkDotColors = true;
        config.ShowLineOutline = false;
        pixels = Draw(config);
        if (pixels[center + 2] != red || pixels[center + 6] != 0 || pixels[center + 8] != violet)
            throw new Exception("Independent dot outline with line outline disabled");
        config.ShowLineOutline = true;
        config.ShowLeftArm = config.ShowRightArm = config.ShowTopArm = config.ShowBottomArm = false;
        pixels = Draw(config);
        if (pixels[center] != violet || pixels[center + 2] != red || pixels[center + 8] != 0)
            throw new Exception("Linked fill and outline pixels");
        config.LinkDotColors = false;
        config.ShowLeftArm = config.ShowRightArm = config.ShowTopArm = config.ShowBottomArm = true;
        Console.WriteLine("PASS rendered linked dot colors with arms off");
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
        config = new OverlayConfig { LegacyOpacity = 1, ShowTopArm = false };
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
        // AC-009/014. A translucent fill never picks up its own black outline.
        config = new OverlayConfig { LegacyOpacity = 1, DotOpacity = 0.5, LineOpacity = 0.25,
            OutlineThickness = 3, DotOutlineThickness = 3, Gap = 0 };
        pixels = Draw(config);
        if (Math.Abs((int)((uint)pixels[center] >> 24) - 128) > 1 ||
            Math.Abs((int)((uint)pixels[center + 20] >> 24) - 64) > 1 ||
            (int)((uint)pixels[center + 3] >> 24) != 255)
            throw new Exception("Opacity compounded at overlap");
        Console.WriteLine("PASS independent alpha at overlap");
        config = new OverlayConfig { LegacyOpacity = 1, DotSize = 4, Shape = DotShape.Circle,
            Thickness = 1, ShowLineOutline = false, ShowDotOutline = false };
        pixels = Draw(config);
        int corner = center + 1 + 3440;
        if (pixels[corner] == 0 || (uint)pixels[corner] >> 24 == 255 ||
            pixels[center+20] != violet || pixels[center+20+3440] != 0) throw new Exception("AA leaked or missing");
        config.DotAntialias = false;
        if (Draw(config)[corner] != 0) throw new Exception("circle AA off");
        config.Shape = DotShape.Ring;
        config.DotSize = 10;
        config.RingThickness = 2;
        config.ShowDotOutline = true;
        config.Gap = 0;
        config.ShowLineOutline = true;
        config.OutlineThickness = 10;
        pixels = Draw(config);
        if (pixels[center] != 0 || pixels[center+3] != violet || pixels[center+5] != black)
            throw new Exception("ring hole and rim");
        config.DotOpacity = 0;
        config.DotOutlineOpacity = 0.5;
        pixels = Draw(config);
        if (pixels[center+3] != 0 || Math.Abs((int)((uint)pixels[center+5] >> 24) - 128) > 1)
            throw new Exception("translucent ring above thick arms");
        config.ShowDot = false;
        config.DotOpacity = 1;
        config.ShowLineOutline = false;
        if (Draw(config)[center+3] != 0) throw new Exception("hidden ring");
        Console.WriteLine("PASS independent AA, 1px arms, ring and dot switch");
        SiblingWindows(main);
        ObserveStartup(main);
        ProfileSummary();
        Profiles(main);
        app.Shutdown();
    }
}
