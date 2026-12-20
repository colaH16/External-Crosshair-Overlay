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
            [FieldOffset(4)] public ushort Buttons;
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
        readonly HwndSource source;
        readonly Action<int> mouse;
        readonly Action<int, bool> key;

        static bool Register(IntPtr hwnd, uint flags)
        {
            var devices = new[] {
                new Device { Page = 1, Usage = 2, Flags = flags, Target = hwnd },
                new Device { Page = 1, Usage = 6, Flags = flags, Target = hwnd }
            };
            return RegisterRawInputDevices(devices, 2, (uint)Marshal.SizeOf(typeof(Device)));
        }

        public RawInput(IntPtr hwnd, Action<int> mouse, Action<int, bool> key)
        {
            source = HwndSource.FromHwnd(hwnd);
            this.mouse = mouse;
            this.key = key;
            if (!Register(hwnd, 0x100)) throw new Win32Exception(Marshal.GetLastWin32Error()); // INPUTSINK
            source.AddHook(Receive);
        }

        public static int CurrentButtons() =>
            (GetAsyncKeyState(1) < 0 ? 1 : 2) |
            (GetAsyncKeyState(4) < 0 ? 16 : 32) |
            (GetAsyncKeyState(2) < 0 ? 4 : 8) |
            (GetAsyncKeyState(5) < 0 ? 64 : 128) |
            (GetAsyncKeyState(6) < 0 ? 256 : 512);

        IntPtr Receive(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg != 0x00FF) return IntPtr.Zero; // WM_INPUT
            uint size = PacketSize;
            Packet p;
            if (GetRawInputData(lParam, 0x10000003, out p, ref size, HeaderSize) == size && size <= PacketSize)
            {
                if (p.Header.Type == 0 && (p.Data.Buttons & 0x03FF) != 0) mouse(p.Data.Buttons);
                if (p.Header.Type == 1) key(p.Data.Key, (p.Data.KeyFlags & 1) == 0);
            }
            return IntPtr.Zero; // Leave WM_INPUT cleanup to DefWindowProc.
        }

        public void Dispose()
        {
            source.RemoveHook(Receive);
            Register(IntPtr.Zero, 1); // RIDEV_REMOVE
        }
    }
}
