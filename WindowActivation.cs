using System.Runtime.InteropServices;

namespace GameThermal80;

internal static class WindowActivation
{
    public const string Title = "Game Thermal 80";
    private const uint AllowThisMessage = 1;
    public static readonly uint ShowMessage = RegisterWindowMessage("GameThermal80.ShowDashboard.DC18743D");

    public static void AllowShortcutActivation(IntPtr window)
    {
        // The message only opens the dashboard. It accepts no data or privileged commands.
        if (ShowMessage != 0)
            ChangeWindowMessageFilterEx(window, ShowMessage, AllowThisMessage, IntPtr.Zero);
    }

    public static bool ShowExisting()
    {
        var window = FindWindow(null, Title);
        return window != IntPtr.Zero && ShowMessage != 0
            && PostMessage(window, ShowMessage, IntPtr.Zero, IntPtr.Zero);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string name);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? className, string windowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool ChangeWindowMessageFilterEx(IntPtr window, uint message, uint action, IntPtr info);
}
