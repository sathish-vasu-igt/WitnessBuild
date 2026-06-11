using System;
using System.Runtime.InteropServices;
using WitnessBuild;

static partial class NativeMethods
{
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? lpClassName, string lpWindowName);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    public static void FocusWindow(int hwnd) => SetForegroundWindow(new IntPtr(hwnd));

    /// <summary>
    /// Returns the handle of the currently active foreground window.
    /// </summary>
    public static IntPtr GetActiveWindow() => GetForegroundWindow();

    /// <summary>
    /// Finds a window by its title and brings it to the foreground.
    /// Returns true if the window was found and focused.
    /// </summary>
    public static bool FocusWindowByTitle(string title)
    {
        var hwnd = FindWindow(null, title);
        if (hwnd == IntPtr.Zero) return false;
        ShowWindow(hwnd, SW_RESTORE);
        return SetForegroundWindow(hwnd);
    }

    /// <summary>
    /// Finds a window by title and returns its handle (IntPtr.Zero if not found).
    /// </summary>
    public static IntPtr FindWindowHandle(string title) => FindWindow(null, title);

    /// <summary>
    /// Brings a window to the foreground by its handle.
    /// </summary>
    public static bool FocusWindowByHandle(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        ShowWindow(hwnd, SW_RESTORE);
        return SetForegroundWindow(hwnd);
    }

    [DllImport("user32.dll", SetLastError = true)]
    public static extern uint SendInput(uint nInputs, InputSimulator.INPUT[] pInputs, int cbSize);

    private const int SM_CXSCREEN = 0;
    private const int SM_CYSCREEN = 1;

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    /// <summary>Returns the primary screen width in pixels.</summary>
    public static int GetScreenWidth() => GetSystemMetrics(SM_CXSCREEN);

    /// <summary>Returns the primary screen height in pixels.</summary>
    public static int GetScreenHeight() => GetSystemMetrics(SM_CYSCREEN);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetConsoleWindow();

    private const int SW_MINIMIZE = 6;
    private const int SW_MAXIMIZE = 3;
    private const int SW_RESTORE = 9;

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    /// <summary>Minimizes the console window so it is not captured during screen recording.</summary>
    public static void MinimizeConsole()
    {
        var hwnd = GetConsoleWindow();
        if (hwnd != IntPtr.Zero)
            ShowWindow(hwnd, SW_MINIMIZE);
    }

    /// <summary>Restores the console window to its normal state.</summary>
    public static void RestoreConsole()
    {
        var hwnd = GetConsoleWindow();
        if (hwnd != IntPtr.Zero)
            ShowWindow(hwnd, SW_RESTORE);
    }

    /// <summary>
    /// Minimizes the window with the specified HWND.
    /// </summary>
    public static void MinimizeWindow(int hwnd)
    {
        ShowWindow((nint)hwnd, SW_MINIMIZE);
    }

    /// <summary>
    /// Maximizes the window with the specified HWND to fill the screen.
    /// </summary>
    public static void MaximizeWindow(int hwnd)
    {
        ShowWindow((nint)hwnd, SW_MAXIMIZE);
    }
}