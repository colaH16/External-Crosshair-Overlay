using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace External_Crosshair_Overlay
{
    // Receive asynchronous input while the game has focus. Never suppress a device event.
    internal sealed class RawInput : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Device
        {
            public ushort Page, Usage;
            public uint Flags;
            public IntPtr Target;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Header
        {
            public uint Type, Size;
            public IntPtr Device, Param;
        }
        // RAWMOUSE.usButtonFlags and RAWKEYBOARD.VKey are at offsets 4 and 6.
        [StructLayout(LayoutKind.Explicit, Size = 24)]
        struct Payload
        {
            [FieldOffset(0)] public ushort MouseFlags;
            [FieldOffset(4)] public ushort Buttons;
            [FieldOffset(12)] public int MouseX;
            [FieldOffset(16)] public int MouseY;
            [FieldOffset(2)] public ushort KeyFlags;
            [FieldOffset(6)] public ushort Key;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Packet { public Header Header; public Payload Data; }

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool RegisterRawInputDevices(Device[] devices, uint count, uint size);
        [DllImport("user32.dll")]
        static extern uint GetRawInputData(IntPtr input, uint command, out Packet packet, ref uint size, uint header);
        [DllImport("user32.dll")]
        static extern short GetAsyncKeyState(int key);

        static readonly uint HeaderSize = (uint)Marshal.SizeOf(typeof(Header));
        static readonly uint PacketSize = (uint)Marshal.SizeOf(typeof(Packet));
        delegate void ForegroundCallback(IntPtr hook, uint id, IntPtr hwnd, int obj, int child, uint thread, uint time);
        [DllImport("user32.dll")]
        static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, ForegroundCallback handler,
            uint process, uint thread, uint flags);
        [DllImport("user32.dll")]
        static extern bool UnhookWinEvent(IntPtr hook);

        readonly ForegroundCallback foreground;
        readonly IntPtr foregroundHook;
        readonly Action resync;
        readonly HwndSource source;
        readonly Action<int, long> mouse;
        readonly Action<int, bool, long> key;

        static bool Register(IntPtr hwnd, uint flags)
        {
            var devices = new[] {
                new Device { Page = 1, Usage = 2, Flags = flags, Target = hwnd },
                new Device { Page = 1, Usage = 6, Flags = flags, Target = hwnd }
            };
            return RegisterRawInputDevices(devices, 2, (uint)Marshal.SizeOf(typeof(Device)));
        }

        public RawInput(IntPtr hwnd, Action<int, long> mouse, Action<int, bool, long> key,
            Action<IntPtr> focus, Action resync)
        {
            source = HwndSource.FromHwnd(hwnd);
            this.mouse = mouse;
            this.key = key;
            this.resync = resync;
            if (!Register(hwnd, 0x2100)) throw new Win32Exception(Marshal.GetLastWin32Error()); // INPUTSINK
            source.AddHook(Receive);
            // EVENT_SYSTEM_FOREGROUND, out of context. Track() also reconciles missed events.
            foreground = (hook, id, window, obj, child, thread, time) => focus(window);
            foregroundHook = SetWinEventHook(3, 3, IntPtr.Zero, foreground, 0, 0, 0);
        }

        public static bool IsDown(int key) => GetAsyncKeyState(key) < 0;

        public static int CurrentButtons() =>
            (GetAsyncKeyState(1) < 0 ? 1 : 2) |
            (GetAsyncKeyState(4) < 0 ? 16 : 32) |
            (GetAsyncKeyState(2) < 0 ? 4 : 8) |
            (GetAsyncKeyState(5) < 0 ? 64 : 128) |
            (GetAsyncKeyState(6) < 0 ? 256 : 512);

        // Armed only during idle hiding. Movement/wheels never trigger button actions.
        internal Action<long> WakeOnMouseActivity { get; set; }

        void DispatchMouse(int flags, int x, int y, bool absolute, long start)
        {
            if ((flags & 0x03FF) != 0) mouse(flags, start);
            else if (WakeOnMouseActivity != null &&
                (x != 0 || y != 0 || absolute || (flags & 0x0C00) != 0))
                WakeOnMouseActivity(start);
        }

        IntPtr Receive(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == 0x00FE || (msg == 0x0218 && (wParam.ToInt64() == 18 || wParam.ToInt64() == 7)))
                resync(); // WM_INPUT_DEVICE_CHANGE or resume from sleep
            if (msg != 0x00FF) return IntPtr.Zero; // WM_INPUT
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            uint size = PacketSize;
            Packet p;
            // A keyboard payload is shorter than RAWMOUSE. Check bytes copied,
            // not the in/out capacity supplied to GetRawInputData.
            uint bytes = GetRawInputData(lParam, 0x10000003, out p, ref size, HeaderSize);
            if (bytes < HeaderSize || bytes > PacketSize) return IntPtr.Zero;
            if (p.Header.Type == 0 && bytes >= HeaderSize + 24)
                DispatchMouse(p.Data.Buttons, p.Data.MouseX, p.Data.MouseY, (p.Data.MouseFlags & 1) != 0, start);
            if (p.Header.Type == 1 && bytes >= HeaderSize + 16)
                key(p.Data.Key, (p.Data.KeyFlags & 1) == 0, start);
            return IntPtr.Zero; // Leave WM_INPUT cleanup to DefWindowProc.
        }

        public void Dispose()
        {
            if (foregroundHook != IntPtr.Zero) UnhookWinEvent(foregroundHook);
            source.RemoveHook(Receive);
            Register(IntPtr.Zero, 1); // RIDEV_REMOVE
        }
    }
}
