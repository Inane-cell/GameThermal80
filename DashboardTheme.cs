using System.Runtime.InteropServices;

namespace GameThermal80;

internal static class DashboardTheme
{
    public static readonly Color Background = Color.FromArgb(12, 19, 30);
    public static readonly Color Surface = Color.FromArgb(20, 31, 46);
    public static readonly Color Raised = Color.FromArgb(29, 44, 62);
    public static readonly Color Border = Color.FromArgb(48, 68, 88);
    public static readonly Color Ink = Color.FromArgb(236, 244, 252);
    public static readonly Color Muted = Color.FromArgb(165, 184, 205);
    public static readonly Color Accent = Color.FromArgb(128, 241, 209);
    public static readonly Color AccentSurface = Color.FromArgb(23, 62, 62);
    public static readonly Color Alert = Color.FromArgb(255, 172, 126);

    public static void ApplyDarkCaption(IntPtr window)
    {
        const uint useImmersiveDarkMode = 20;
        var enabled = 1;
        DwmSetWindowAttribute(window, useImmersiveDarkMode, in enabled, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, uint attribute, in int value, uint size);
}
