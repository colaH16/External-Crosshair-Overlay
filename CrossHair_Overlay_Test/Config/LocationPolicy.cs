using System;
using System.Runtime.InteropServices;

namespace External_Crosshair_Overlay.Config
{
    public enum LocationPreference { Auto, Portable, Documents }

    public static class ConfigLocation
    {
        public static bool UseDocuments(bool explicitDocuments, LocationPreference saved,
            Func<bool> portableExists, Func<bool> documentsExists)
        {
            if (explicitDocuments || saved == LocationPreference.Documents) return true;
            if (saved == LocationPreference.Portable) return false;
            return !portableExists() && documentsExists();
        }
    }

    public static class IdleTime
    {
        [StructLayout(LayoutKind.Sequential)]
        struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }

        [DllImport("user32.dll")]
        static extern bool GetLastInputInfo(ref LASTINPUTINFO info);

        public static uint Elapsed(uint now, uint last)
        {
            uint delta = unchecked(now - last);
            return delta > int.MaxValue ? 0u : delta; // last slightly ahead of now
        }

        public static bool HideAfter(int seconds, uint elapsed) =>
            seconds > 0 && elapsed >= (uint)seconds * 1000u;

        public static uint Milliseconds()
        {
            var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO)) };
            if (!GetLastInputInfo(ref info)) return 0; // on failure, stay visible
            return Elapsed(unchecked((uint)Environment.TickCount), info.dwTime);
        }
    }
}
