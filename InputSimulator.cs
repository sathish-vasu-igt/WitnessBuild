using System.Runtime.InteropServices;

namespace WitnessBuild;

static class InputSimulator
{
    [StructLayout(LayoutKind.Sequential)]
    public struct INPUT { public uint type; public INPUTUNION U; }

    [StructLayout(LayoutKind.Explicit)]
    public struct INPUTUNION { [FieldOffset(0)] public KEYBDINPUT ki; }

    [StructLayout(LayoutKind.Sequential)]
    public struct KEYBDINPUT { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }

    private const uint INPUT_KEYBOARD = 1;
    private const ushort VK_LWIN = 0x5B;
    private const ushort VK_SHIFT = 0x10;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    private const uint MOUSEEVENTF_MOVE = 0x0001;
    private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    private const uint MOUSEEVENTF_LEFTUP = 0x0004;
    private const uint MOUSEEVENTF_ABSOLUTE = 0x8000;

    /// <summary>
    /// Sends Ctrl+End to scroll to the bottom of the active window.
    /// </summary>
    public static void SendCtrlEnd()
    {
        const byte VK_CONTROL = 0x11;
        const byte VK_END = 0x23;

        keybd_event(VK_CONTROL, 0, 0, UIntPtr.Zero);
        keybd_event(VK_END, 0, 0, UIntPtr.Zero);
        keybd_event(VK_END, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        keybd_event(VK_CONTROL, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    /// <summary>
    /// Sends a single key press and release.
    /// </summary>
    public static void SendKey(byte vk)
    {
        keybd_event(vk, 0, 0, UIntPtr.Zero);
        keybd_event(vk, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    public static void SendWinShift(char letter)
    {
        ushort vk = (ushort)char.ToUpperInvariant(letter);
        var inputs = new List<INPUT>();
        void kd(ushort v) { inputs.Add(new INPUT { type = INPUT_KEYBOARD, U = new INPUTUNION { ki = new KEYBDINPUT { wVk = v } } }); }
        void ku(ushort v) { inputs.Add(new INPUT { type = INPUT_KEYBOARD, U = new INPUTUNION { ki = new KEYBDINPUT { wVk = v, dwFlags = KEYEVENTF_KEYUP } } }); }
        kd(VK_LWIN); kd(VK_SHIFT); kd(vk); ku(vk); ku(VK_SHIFT); ku(VK_LWIN);
        NativeMethods.SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
    }

    /// <summary>
    /// Simulates a mouse click-drag from (x1, y1) to (x2, y2) in absolute screen coordinates.
    /// Uses <see cref="NativeMethods"/> for screen dimensions to avoid duplicate P/Invoke.
    /// </summary>
    public static void MouseDrag(int x1, int y1, int x2, int y2)
    {
        int screenW = NativeMethods.GetScreenWidth();
        int screenH = NativeMethods.GetScreenHeight();

        int absX1 = (int)((x1 * 65535.0) / (screenW - 1));
        int absY1 = (int)((y1 * 65535.0) / (screenH - 1));
        int absX2 = (int)((x2 * 65535.0) / (screenW - 1));
        int absY2 = (int)((y2 * 65535.0) / (screenH - 1));

        mouse_event(MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE, absX1, absY1, 0, UIntPtr.Zero);
        Thread.Sleep(200);
        mouse_event(MOUSEEVENTF_LEFTDOWN | MOUSEEVENTF_ABSOLUTE, absX1, absY1, 0, UIntPtr.Zero);
        Thread.Sleep(100);
        mouse_event(MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE, absX2, absY2, 0, UIntPtr.Zero);
        Thread.Sleep(200);
        mouse_event(MOUSEEVENTF_LEFTUP | MOUSEEVENTF_ABSOLUTE, absX2, absY2, 0, UIntPtr.Zero);
    }

    /// <summary>
    /// Types a string character-by-character into the foreground window
    /// with a delay between each character to create a typewriter effect.
    /// </summary>
    public static void TypeText(string text, int charDelayMs = 20)
    {
        foreach (char c in text)
        {
            // Use SendInput with UNICODE scan code — handles all chars
            var down = new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new INPUTUNION
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = 0,
                        wScan = (ushort)c,
                        dwFlags = 0x0004 // KEYEVENTF_UNICODE
                    }
                }
            };
            var up = new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new INPUTUNION
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = 0,
                        wScan = (ushort)c,
                        dwFlags = 0x0004 | KEYEVENTF_KEYUP
                    }
                }
            };
            NativeMethods.SendInput(2, new[] { down, up }, Marshal.SizeOf<INPUT>());
            Thread.Sleep(charDelayMs);
        }
    }

    /// <summary>
    /// Sends an Enter key press to the foreground window.
    /// </summary>
    public static void SendEnter()
    {
        const byte VK_RETURN = 0x0D;
        keybd_event(VK_RETURN, 0, 0, UIntPtr.Zero);
        keybd_event(VK_RETURN, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint dwFlags, int dx, int dy, int dwData, UIntPtr dwExtraInfo);
}