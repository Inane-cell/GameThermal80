using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace GameThermal80;

internal static class GameDiscovery
{
    private static readonly string[] LibraryFolders = [@"\steamapps\common\", @"\Epic Games\", @"\XboxGames\", @"\GOG Games\"];

    public static string? ForegroundGame()
    {
        var window = GetForegroundWindow();
        if (window == IntPtr.Zero || GetWindowThreadProcessId(window, out var id) == 0 || id == Environment.ProcessId)
            return null;

        try
        {
            using var process = Process.GetProcessById((int)id);
            var path = process.MainModule?.FileName;
            return path is not null && IsGamePath(path) ? Path.GetFileName(path) : null;
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    internal static bool IsGamePath(string path)
    {
        if (!string.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase))
            return false;
        var normalized = path.Replace('/', '\\');
        if (normalized.Contains(@"\Epic Games\Launcher\", StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains(@"\steamapps\common\Steamworks Shared\", StringComparison.OrdinalIgnoreCase))
            return false;
        return LibraryFolders.Any(folder => normalized.Contains(folder, StringComparison.OrdinalIgnoreCase));
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
}
