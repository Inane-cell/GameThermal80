using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace GameThermal80;

internal sealed record MonitorStatus(CpuSample Sample, FrequencyLimit? Limit, string Text, bool Warning = false);

internal static class MonitorSession
{
    public static async Task Run(string folder, string journal, IReadOnlyList<string> games, bool allLoads,
        IProgress<MonitorStatus> progress, CancellationToken cancellation, Func<AppSettings>? preferences = null)
    {
        WindowsPower.Recover(journal);
        using var telemetry = new CpuTelemetry();
        using var process = Process.GetCurrentProcess();
        var windowsSession = process.SessionId;
        WindowsPower? power = null;
        StreamWriter? log = null;

        try
        {
            var control = new ThermalControl();
            var elapsed = Stopwatch.StartNew();
            var lastTick = TimeSpan.Zero;
            var goodSamples = 0;
            var missingSamples = 0;
            var aboveLimitSamples = 0;

            while (!cancellation.IsCancellationRequested)
            {
                var tick = elapsed.Elapsed;
                var afterResume = tick - lastTick > TimeSpan.FromSeconds(4);
                lastTick = tick;
                var options = preferences?.Invoke();
                var game = allLoads ? "Все нагрузки" : FindRunningGame(options?.Games ?? games, windowsSession);
                var onAc = SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Online;
                if (power is not null && !power.IsActive)
                    throw new InvalidOperationException("Схема питания была переключена в Windows. Управление остановлено.");

                if (power is not null && (!onAc || game is null))
                {
                    power.Dispose();
                    power = null;
                    log?.Dispose();
                    log = null;
                }

                CpuSample sample;
                try
                {
                    sample = telemetry.Read();
                }
                catch (Exception) when (power is not null)
                {
                    sample = default;
                }

                cancellation.ThrowIfCancellationRequested();
                if (sample.Temperature is null)
                {
                    goodSamples = 0;
                    missingSamples++;
                    if (power is null && missingSamples >= 3)
                        throw new InvalidOperationException("Датчик CPU Package недоступен. Установите подписанный PawnIO и запустите приложение от администратора.");
                }
                else
                {
                    missingSamples = 0;
                    goodSamples++;
                }

                var message = !onAc ? "Ожидание питания от сети"
                    : game is null ? "Ожидание игры из списка"
                    : "Проверка датчика CPU Package";
                var warning = false;

                if (onAc && game is not null)
                {
                    if (power is null && goodSamples >= 2)
                    {
                        control = new ThermalControl();
                        aboveLimitSamples = 0;
                        var initial = control.Next(new(ThermalControl.Maximum, true), sample, restart: true);
                        power = new WindowsPower(journal, initial);
                    }
                    else if (power is not null)
                    {
                        var next = control.Next(power.Current, sample, afterResume);
                        if (next != power.Current)
                            power.Apply(next);
                    }

                    if (power is not null)
                    {
                        if (options?.WriteCsv != false)
                            log ??= OpenLog(folder, game);
                        else if (log is not null)
                        {
                            log.Dispose();
                            log = null;
                        }
                        var limit = power.Current;
                        var aboveLimit = sample.Clock > limit.MHz + 400 && sample.Power >= 20;
                        aboveLimitSamples = aboveLimit ? aboveLimitSamples + 1 : 0;
                        warning = !limit.Boost || aboveLimitSamples >= 5;
                        message = sample.Temperature is null ? "Потерян сигнал датчика • включено защитное ограничение"
                            : !limit.Boost && sample.Temperature >= ThermalControl.Target + 6
                                ? "Высокая температура • усиленное ограничение частоты"
                            : !limit.Boost ? "Охлаждение • временно отключён Turbo Boost"
                            : aboveLimitSamples >= 5 ? "Измеренная частота превышает запрос Windows"
                            : $"Регулирование • {game}";
                        log?.WriteLine(FormattableString.Invariant(
                            $"{DateTimeOffset.Now:O},{sample.Temperature:F1},{sample.Power:F1},{sample.Load:F1},{sample.Clock:F0},{limit.MHz},{(limit.Boost ? 1 : 0)}"));
                    }
                }

                progress.Report(new(sample, power?.Current, message, warning));
                var remaining = TimeSpan.FromSeconds(1) - (elapsed.Elapsed - tick);
                if (remaining > TimeSpan.Zero)
                    await Task.Delay(remaining, cancellation);
            }
        }
        finally
        {
            try { power?.Dispose(); }
            finally { log?.Dispose(); }
        }
    }

    private static string? FindRunningGame(IReadOnlyList<string> games, int session)
    {
        foreach (var game in games)
        {
            var processes = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(game));
            try
            {
                foreach (var process in processes)
                {
                    try
                    {
                        if (process.SessionId == session)
                            return game;
                    }
                    catch (InvalidOperationException) { /* The game exited between calls. */ }
                }
            }
            finally
            {
                foreach (var process in processes)
                    process.Dispose();
            }
        }
        return null;
    }

    private static StreamWriter OpenLog(string folder, string game)
    {
        var logs = Path.Combine(folder, "logs");
        Directory.CreateDirectory(logs);
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
        var path = Path.Combine(logs, $"{stamp}-{game}.csv");
        var writer = new StreamWriter(path, append: false, new UTF8Encoding(true)) { AutoFlush = true };
        writer.WriteLine("timestamp,cpu_package_c,cpu_package_w,cpu_load_pct,cpu_peak_clock_mhz,requested_cap_mhz,turbo_enabled");
        return writer;
    }
}
