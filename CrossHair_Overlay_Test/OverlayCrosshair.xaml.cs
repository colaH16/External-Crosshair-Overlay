using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using External_Crosshair_Overlay.Config;

namespace External_Crosshair_Overlay
{
    public partial class OverlayCrosshair : Window
    {
        [StructLayout(LayoutKind.Sequential)]
        struct PointPx { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)]
        struct Bounds { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        struct MonitorInfo { public int Size; public Bounds Screen, Work; public uint Flags; }

        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd, out Bounds rect);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd, ref PointPx pt);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hwnd, int index, int value);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after,
            int x, int y, int width, int height, uint flags);

        IntPtr handle;
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out Bounds rect);
        public OverlayCrosshair() { InitializeComponent(); }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            handle = new WindowInteropHelper(this).Handle;
            const int style = -20, transparent = 0x20, noActivate = 0x08000000;
            SetWindowLong(handle, style, GetWindowLong(handle, style) | transparent | noActivate);
        }

        public void Track(IntPtr target, Reach reach)
        {
            Bounds client;
            var origin = new PointPx();
            if (target == IntPtr.Zero || IsIconic(target) || !IsWindowVisible(target)
                || !GetClientRect(target, out client) || client.Right <= 0 || client.Bottom <= 0
                || !ClientToScreen(target, ref origin))
            {
                if (IsVisible) Hide();
                return;
            }

            var area = new Bounds { Left = origin.X, Top = origin.Y,
                Right = origin.X + client.Right, Bottom = origin.Y + client.Bottom };
            if (reach == Reach.Monitor)
            {
                var monitor = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
                if (GetMonitorInfo(MonitorFromWindow(target, 2), ref monitor)) area = monitor.Screen;
            }

            // The center belongs to the game, even when the lines extend beyond a window.
            Sight.Center(origin.X + client.Right / 2 - area.Left, origin.Y + client.Bottom / 2 - area.Top);
            // WPF can move or resize the HWND after a per-monitor DPI transition.
            Bounds actual;
            if (IsVisible && GetWindowRect(handle, out actual) &&
                area.Left == actual.Left && area.Top == actual.Top &&
                area.Right == actual.Right && area.Bottom == actual.Bottom) return;
            if (!IsVisible) Show();
            SetWindowPos(handle, new IntPtr(-1), area.Left, area.Top, area.Right - area.Left,
                area.Bottom - area.Top, 0x0010); // SWP_NOACTIVATE
        }
    }
}
