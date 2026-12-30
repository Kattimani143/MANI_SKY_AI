using System.Runtime.InteropServices;
using System.Text;

namespace ManiSkyAI.Automation;

/// <summary>
/// Native Win32 API wrapper (user32.dll / shcore.dll) for exact mouse, Unicode keyboard, DPI, and window control.
/// </summary>
public static class Win32Native
{
    public const uint INPUT_MOUSE = 0;
    public const uint INPUT_KEYBOARD = 1;

    public const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    public const uint MOUSEEVENTF_LEFTUP = 0x0004;
    public const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
    public const uint MOUSEEVENTF_RIGHTUP = 0x0010;
    public const uint MOUSEEVENTF_WHEEL = 0x0800;

    public const uint KEYEVENTF_KEYUP = 0x0002;
    public const uint KEYEVENTF_UNICODE = 0x0004;

    public const int SW_MINIMIZE = 6;
    public const int SW_MAXIMIZE = 3;
    public const int SW_RESTORE = 9;

    [StructLayout(LayoutKind.Sequential)]
    public struct INPUT
    {
        public uint type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    public struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public int mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc enumProc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);

    [DllImport("user32.dll")]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("shcore.dll")]
    private static extern int SetProcessDpiAwareness(int value);

    [DllImport("user32.dll")]
    private static extern bool SetProcessDPIAware();

    public static void EnableDpiAwareness()
    {
        try { SetProcessDpiAwareness(2); }
        catch { try { SetProcessDPIAware(); } catch { } }
    }

    public static void MoveMouse(int x, int y) => SetCursorPos(x, y);

    public static void LeftClick(int x, int y)
    {
        SetCursorPos(x, y);
        Thread.Sleep(25);
        SendMouseFlag(MOUSEEVENTF_LEFTDOWN);
        SendMouseFlag(MOUSEEVENTF_LEFTUP);
    }

    public static void RightClick(int x, int y)
    {
        SetCursorPos(x, y);
        Thread.Sleep(25);
        SendMouseFlag(MOUSEEVENTF_RIGHTDOWN);
        SendMouseFlag(MOUSEEVENTF_RIGHTUP);
    }

    public static void DoubleClick(int x, int y)
    {
        LeftClick(x, y);
        Thread.Sleep(60);
        LeftClick(x, y);
    }

    public static void Scroll(int x, int y, int wheelNotches)
    {
        SetCursorPos(x, y);
        var input = new INPUT
        {
            type = INPUT_MOUSE,
            U = new InputUnion
            {
                mi = new MOUSEINPUT { mouseData = wheelNotches * 120, dwFlags = MOUSEEVENTF_WHEEL }
            }
        };
        SendInput(1, [input], Marshal.SizeOf<INPUT>());
    }

    public static void DragDrop(int startX, int startY, int endX, int endY, int steps = 16)
    {
        SetCursorPos(startX, startY);
        Thread.Sleep(40);
        SendMouseFlag(MOUSEEVENTF_LEFTDOWN);
        for (var i = 1; i <= steps; i++)
        {
            var cx = startX + (int)Math.Round((endX - startX) * (i / (double)steps));
            var cy = startY + (int)Math.Round((endY - startY) * (i / (double)steps));
            SetCursorPos(cx, cy);
            Thread.Sleep(15);
        }
        SendMouseFlag(MOUSEEVENTF_LEFTUP);
    }

    /// <summary>Types arbitrary Unicode text including Telugu script directly via KEYEVENTF_UNICODE.</summary>
    public static void TypeUnicodeText(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        foreach (var ch in text)
        {
            if (ch == '\r') continue;
            if (ch == '\n') { PressVirtualKey(0x0D); continue; }
            var down = new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion { ki = new KEYBDINPUT { wVk = 0, wScan = ch, dwFlags = KEYEVENTF_UNICODE } }
            };
            var up = new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion { ki = new KEYBDINPUT { wVk = 0, wScan = ch, dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP } }
            };
            SendInput(2, [down, up], Marshal.SizeOf<INPUT>());
            Thread.Sleep(8);
        }
    }

    public static void PressVirtualKey(ushort vk)
    {
        var down = new INPUT { type = INPUT_KEYBOARD, U = new InputUnion { ki = new KEYBDINPUT { wVk = vk } } };
        var up = new INPUT { type = INPUT_KEYBOARD, U = new InputUnion { ki = new KEYBDINPUT { wVk = vk, dwFlags = KEYEVENTF_KEYUP } } };
        SendInput(2, [down, up], Marshal.SizeOf<INPUT>());
    }

    public static void PressHotkey(IEnumerable<string> keys)
    {
        var vks = keys.Select(MapKeyToVk).Where(v => v != 0).ToList();
        if (vks.Count == 0) return;

        foreach (var vk in vks)
        {
            var down = new INPUT { type = INPUT_KEYBOARD, U = new InputUnion { ki = new KEYBDINPUT { wVk = vk } } };
            SendInput(1, [down], Marshal.SizeOf<INPUT>());
            Thread.Sleep(15);
        }
        for (var i = vks.Count - 1; i >= 0; i--)
        {
            var up = new INPUT { type = INPUT_KEYBOARD, U = new InputUnion { ki = new KEYBDINPUT { wVk = vks[i], dwFlags = KEYEVENTF_KEYUP } } };
            SendInput(1, [up], Marshal.SizeOf<INPUT>());
            Thread.Sleep(10);
        }
    }

    public static bool SwitchToWindow(string titleContains)
    {
        var hWnd = FindWindowByTitle(titleContains);
        if (hWnd == IntPtr.Zero) return false;
        ShowWindow(hWnd, SW_RESTORE);
        return SetForegroundWindow(hWnd);
    }

    public static bool MinimizeWindow(string titleOrActive)
    {
        var hWnd = string.IsNullOrWhiteSpace(titleOrActive) || titleOrActive.Equals("active", StringComparison.OrdinalIgnoreCase)
            ? GetForegroundWindow()
            : FindWindowByTitle(titleOrActive);
        return hWnd != IntPtr.Zero && ShowWindow(hWnd, SW_MINIMIZE);
    }

    public static bool MaximizeWindow(string titleOrActive)
    {
        var hWnd = string.IsNullOrWhiteSpace(titleOrActive) || titleOrActive.Equals("active", StringComparison.OrdinalIgnoreCase)
            ? GetForegroundWindow()
            : FindWindowByTitle(titleOrActive);
        return hWnd != IntPtr.Zero && ShowWindow(hWnd, SW_MAXIMIZE);
    }

    public static List<string> ListVisibleWindows()
    {
        var titles = new List<string>();
        EnumWindows((hWnd, _) =>
        {
            if (!IsWindowVisible(hWnd)) return true;
            var len = GetWindowTextLength(hWnd);
            if (len <= 0) return true;
            var sb = new StringBuilder(len + 1);
            GetWindowText(hWnd, sb, sb.Capacity);
            var t = sb.ToString().Trim();
            if (!string.IsNullOrEmpty(t)) titles.Add(t);
            return true;
        }, IntPtr.Zero);
        return titles;
    }

    private static IntPtr FindWindowByTitle(string titleContains)
    {
        var found = IntPtr.Zero;
        var needle = (titleContains ?? string.Empty).Trim();
        EnumWindows((hWnd, _) =>
        {
            if (!IsWindowVisible(hWnd)) return true;
            var len = GetWindowTextLength(hWnd);
            if (len <= 0) return true;
            var sb = new StringBuilder(len + 1);
            GetWindowText(hWnd, sb, sb.Capacity);
            var title = sb.ToString();
            if (title.Contains(needle, StringComparison.OrdinalIgnoreCase))
            {
                found = hWnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static void SendMouseFlag(uint flag)
    {
        var inp = new INPUT { type = INPUT_MOUSE, U = new InputUnion { mi = new MOUSEINPUT { dwFlags = flag } } };
        SendInput(1, [inp], Marshal.SizeOf<INPUT>());
    }

    public static ushort MapKeyToVk(string key)
    {
        var k = (key ?? string.Empty).Trim().ToLowerInvariant();
        return k switch
        {
            "ctrl" or "control" => 0x11,
            "alt" => 0x12,
            "shift" => 0x10,
            "win" or "windows" or "meta" => 0x5B,
            "enter" or "return" => 0x0D,
            "esc" or "escape" => 0x1B,
            "tab" => 0x09,
            "space" => 0x20,
            "backspace" => 0x08,
            "delete" or "del" => 0x2E,
            "up" => 0x26,
            "down" => 0x28,
            "left" => 0x25,
            "right" => 0x27,
            "home" => 0x24,
            "end" => 0x23,
            "pageup" or "pgup" => 0x21,
            "pagedown" or "pgdn" => 0x22,
            "f1" => 0x70, "f2" => 0x71, "f3" => 0x72, "f4" => 0x73,
            "f5" => 0x74, "f6" => 0x75, "f7" => 0x76, "f8" => 0x77,
            "f9" => 0x78, "f10" => 0x79, "f11" => 0x7A, "f12" => 0x7B,
            _ when k.Length == 1 && char.IsLetterOrDigit(k[0]) => char.ToUpperInvariant(k[0]),
            _ => 0
        };
    }
}
