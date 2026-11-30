using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace GameThermal80;

internal static class StartupRegistration
{
    public static bool IsAdministrator
    {
        get
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }

    public static string UserSid
    {
        get
        {
            using var identity = WindowsIdentity.GetCurrent();
            return identity.User!.Value;
        }
    }

    public static void Apply(AppSettings previous, AppSettings next)
    {
        if (previous.LaunchWithWindows == next.LaunchWithWindows &&
            (!next.LaunchWithWindows || previous.RunElevated == next.RunElevated))
            return;

        if (IsAdministrator || !(previous.LaunchWithWindows && previous.RunElevated ||
                                 next.LaunchWithWindows && next.RunElevated))
        {
            Configure(next.LaunchWithWindows, next.RunElevated);
            return;
        }

        using var helper = StartElevated($"--set-startup {(next.LaunchWithWindows ? 1 : 0)} {(next.RunElevated ? 1 : 0)} {UserSid}");
        helper.WaitForExit();
        if (helper.ExitCode != 0)
            throw new InvalidOperationException("Планировщик Windows не применил настройку автозапуска.");
    }

    public static Process StartElevated(string arguments) => Process.Start(new ProcessStartInfo(Environment.ProcessPath!)
    {
        UseShellExecute = true,
        Verb = "runas",
        Arguments = arguments
    }) ?? throw new InvalidOperationException("Windows не запустила приложение с повышенными правами.");

    internal static void Configure(bool enabled, bool elevated, string? diagnosticTask = null)
    {
        const int logonInteractive = 3, logonTrigger = 9, execute = 0, createOrUpdate = 6;
        var sid = UserSid;
        var name = diagnosticTask ?? $"Game Thermal 80 ({sid})";
        dynamic scheduler = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", throwOnError: true)!)!;
        scheduler.Connect();
        dynamic root = scheduler.GetFolder("\\");
        if (!enabled)
        {
            try { root.DeleteTask(name, 0); }
            catch (COMException error) when (error.HResult == unchecked((int)0x80070002)) { }
            return;
        }

        dynamic task = scheduler.NewTask(0);
        task.RegistrationInfo.Description = "Game Thermal 80 — запуск после входа в Windows.";
        task.Principal.UserId = sid;
        task.Principal.LogonType = logonInteractive;
        task.Principal.RunLevel = elevated ? 1 : 0;
        task.Settings.ExecutionTimeLimit = "PT0S";
        task.Settings.DisallowStartIfOnBatteries = false;
        task.Settings.StopIfGoingOnBatteries = false;
        task.Settings.MultipleInstances = 2;
        dynamic trigger = task.Triggers.Create(logonTrigger);
        trigger.UserId = sid;
        dynamic action = task.Actions.Create(execute);
        action.Path = Environment.ProcessPath!;
        action.WorkingDirectory = AppContext.BaseDirectory;
        action.Arguments = "--windows-startup";
        root.RegisterTaskDefinition(name, task, createOrUpdate, sid, null, logonInteractive, null);
    }
}
