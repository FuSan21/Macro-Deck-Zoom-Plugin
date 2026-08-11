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

        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc callback, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder buffer, int maxCount);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern void keybd_event(byte virtualKey, byte scanCode, uint flags, IntPtr extraInfo);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out Point point);

        [DllImport("user32.dll")]
        private static extern bool SetCursorPos(int x, int y);

        [StructLayout(LayoutKind.Sequential)]
        private struct Point
        {
            public int X;
            public int Y;
        }

        /// <summary>
        /// Runs an action that moves the mouse, then puts the cursor back.
        ///
        /// Clicking is the only way to reach some Zoom controls, but warping someone's
        /// pointer mid-sentence is its own bug. The round trip is a few milliseconds, so in
        /// practice the cursor never appears to move.
        /// </summary>
        public static void PreservingCursor(Action action)
        {
            var restore = GetCursorPos(out var original);

            try
            {
                action();
            }
            finally
            {
                if (restore)
                {
                    SetCursorPos(original.X, original.Y);
                }
            }
        }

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

        /// <summary>
        /// Child windows of this class anywhere in the process, visible or not.
        ///
        /// This exists for Zoom's meeting toolbar (ZPControlPanelClass), which is the only
        /// surface whose controls can actually be driven. Zoom implements the accessible
        /// default action on that toolbar but not on the floating view's buttons, which are
        /// a read-only description for screen readers — they report a name and a role and
        /// reject every attempt to activate them.
        ///
        /// Crucially the toolbar is not destroyed when Zoom switches to the floating view;
        /// it is merely hidden, and stays fully drivable. So visibility must NOT be required
        /// here, unlike <see cref="FindVisibleTopLevelWindows"/> — requiring it is exactly
        /// why the floating view appeared to be uncontrollable.
        /// </summary>
        public static List<IntPtr> FindChildWindows(string parentClassFragment, string childClassFragment)
        {
            var results = new List<IntPtr>();

            EnumWindows((top, _) =>
            {
                // Filter parents first. Descending into every window on the desktop would
                // mean thousands of callbacks on every poll, for a handful of candidates.
                if (GetClassName(top).IndexOf(parentClassFragment, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    return true;
                }

                EnumChildWindows(top, (child, __) =>
                {
                    if (GetClassName(child).IndexOf(childClassFragment, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        results.Add(child);
                    }

                    return true;
                }, IntPtr.Zero);

                return true;
            }, IntPtr.Zero);

            return results;
        }

        /// <summary>
        /// Top-level windows of this class regardless of visibility.
        ///
        /// The meeting window needs this: switching to the floating view hides it rather
        /// than destroying it, and the recording indicator lives there and nowhere else. A
        /// visible-only search loses the indicator the moment the view changes, which reads
        /// as "not recording" and turns the stop action into a start.
        /// </summary>
        public static List<IntPtr> FindTopLevelWindows(string classFragment)
        {
            var results = new List<IntPtr>();

            EnumWindows((hWnd, _) =>
            {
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
