using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace FuSan21.MacroDeck.Zoom.Uia
{
    internal static class NativeMethods
    {
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder buffer, int maxCount);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern void keybd_event(byte virtualKey, byte scanCode, uint flags, IntPtr extraInfo);

        private const uint KEYEVENTF_KEYUP = 0x0002;

        private const byte VK_MENU = 0x12;    // Alt
        private const byte VK_CONTROL = 0x11;
        private const byte VK_SHIFT = 0x10;

        public static string GetClassName(IntPtr hWnd)
        {
            var buffer = new StringBuilder(256);
            return GetClassName(hWnd, buffer, buffer.Capacity) > 0 ? buffer.ToString() : string.Empty;
        }

        /// <summary>
        /// Visible top-level windows whose class contains <paramref name="classFragment"/>.
        ///
        /// Minimised windows are deliberately excluded: Zoom discards its accessibility
        /// tree while minimised, and a cached element from before still accepts an Invoke
        /// without doing anything. Treating those windows as absent keeps the plugin from
        /// silently reporting success.
        /// </summary>
        public static List<IntPtr> FindVisibleTopLevelWindows(string classFragment)
        {
            var results = new List<IntPtr>();

            EnumWindows((hWnd, _) =>
            {
                if (!IsWindowVisible(hWnd) || IsIconic(hWnd))
                {
                    return true;
                }

                if (GetClassName(hWnd).IndexOf(classFragment, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    results.Add(hWnd);
                }

                return true;
            }, IntPtr.Zero);

            return results;
        }

        /// <summary>True when a visible, non-minimised window of this class exists.</summary>
        public static bool HasVisibleWindow(string classFragment)
        {
            return FindVisibleTopLevelWindows(classFragment).Count > 0;
        }

        /// <summary>True when a window of this class exists but is minimised.</summary>
        public static bool HasMinimisedWindow(string classFragment)
        {
            var found = false;

            EnumWindows((hWnd, _) =>
            {
                if (IsIconic(hWnd) &&
                    GetClassName(hWnd).IndexOf(classFragment, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    found = true;
                    return false;
                }

                return true;
            }, IntPtr.Zero);

            return found;
        }

        /// <summary>
        /// Synthesises a keyboard shortcut. Only reaches Zoom when the user has ticked
        /// "Enable Global Shortcut" for it in Zoom's settings, which is off by default.
        /// </summary>
        public static void SendShortcut(bool alt, bool ctrl, bool shift, byte key)
        {
            if (ctrl) keybd_event(VK_CONTROL, 0, 0, IntPtr.Zero);
            if (alt) keybd_event(VK_MENU, 0, 0, IntPtr.Zero);
            if (shift) keybd_event(VK_SHIFT, 0, 0, IntPtr.Zero);

            keybd_event(key, 0, 0, IntPtr.Zero);
            keybd_event(key, 0, KEYEVENTF_KEYUP, IntPtr.Zero);

            if (shift) keybd_event(VK_SHIFT, 0, KEYEVENTF_KEYUP, IntPtr.Zero);
            if (alt) keybd_event(VK_MENU, 0, KEYEVENTF_KEYUP, IntPtr.Zero);
            if (ctrl) keybd_event(VK_CONTROL, 0, KEYEVENTF_KEYUP, IntPtr.Zero);
        }
    }
}
