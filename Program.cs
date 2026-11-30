using System.Diagnostics;

namespace GameThermal80;

internal static class Program
{
    [STAThread]
    private static int Main(string[] arguments)
    {
        if (arguments is ["--restart-elevated", var processId] && int.TryParse(processId, out var id))
        {
            try
            {
                using var previous = Process.GetProcessById(id);
                previous.WaitForExit(5000);
            }
            catch (ArgumentException) { /* The previous window has closed. */ }
        }

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if (arguments is ["--set-startup", var enabled, var elevated, var sid])
        {
            if (!StartupRegistration.IsAdministrator || sid != StartupRegistration.UserSid ||
                enabled is not ("0" or "1") || elevated is not ("0" or "1"))
                return 1;
            try { StartupRegistration.Configure(enabled == "1", elevated == "1"); return 0; }
            catch (Exception error)
            {
                MessageBox.Show(error.Message, WindowActivation.Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        var windowsStartup = arguments is ["--windows-startup"];
        bool first;
        Mutex singleInstance;
        try
        {
            singleInstance = new Mutex(initiallyOwned: true, @"Local\GameThermal80-DC18743D", out first);
        }
        catch (UnauthorizedAccessException)
        {
            if (!windowsStartup) ShowExisting();
            return 0;
        }

        using (singleInstance)
        {
            if (first)
                RunDashboard(windowsStartup);
            else if (!windowsStartup)
                ShowExisting();
        }
        return 0;
    }

    private static void RunDashboard(bool windowsStartup)
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GameThermal80");
        try
        {
            Directory.CreateDirectory(folder);
            if (!windowsStartup && !StartupRegistration.IsAdministrator &&
                AppSettings.Load(Path.Combine(folder, "settings.json")).RunElevated)
            {
                try
                {
                    using var elevated = StartupRegistration.StartElevated("--restart-elevated " + Environment.ProcessId);
                    return;
                }
                catch (System.ComponentModel.Win32Exception error) when (error.NativeErrorCode == 1223)
                {
                    // Let the user open Settings even when they decline UAC.
                }
            }
            Application.Run(new Dashboard(folder, windowsStartup));
        }
        catch (Exception error)
        {
            MessageBox.Show(error.Message, WindowActivation.Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static void ShowExisting()
    {
        if (!WindowActivation.ShowExisting())
            MessageBox.Show("Приложение уже запущено. Откройте его значком рядом с часами.",
                WindowActivation.Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }
}
