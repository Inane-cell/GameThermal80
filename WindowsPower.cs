using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace GameThermal80;

internal sealed class WindowsPower : IDisposable
{
    private static readonly Guid Processor = new("54533251-82be-4824-96c1-47b60b740d00");
    private static readonly Guid[] Frequency =
    [
        new("75b0ae3f-bce0-45a7-8c89-c9611c25e100"),
        new("75b0ae3f-bce0-45a7-8c89-c9611c25e101")
    ];
    private static readonly Guid[] MaximumState =
    [
        new("bc5038f7-23e0-4960-96da-33abaf5935ec"),
        new("bc5038f7-23e0-4960-96da-33abaf5935ed")
    ];
    private static readonly Guid[] MinimumState =
    [
        new("893dee8e-2bef-41e0-89c6-b55d0929964c"),
        new("893dee8e-2bef-41e0-89c6-b55d0929964d")
    ];
    private static readonly Guid Boost = new("be337238-0d82-4146-a960-4f3749d470c7");

    private readonly string _journal;
    private readonly PlanPair _plans;
    private bool _activated;
    private bool _restored;
    public FrequencyLimit Current { get; private set; }
    public bool IsActive => ActivePlan() == _plans.Temporary;

    internal WindowsPower(string journal, FrequencyLimit initial)
    {
        _journal = journal;
        _plans = new(ActivePlan(), Guid.NewGuid());
        SaveJournal(journal, _plans);

        try
        {
            Duplicate(_plans);
            var name = Encoding.Unicode.GetBytes("Game Thermal 80" + (char)0);
            Check(PowerWriteFriendlyName(IntPtr.Zero, _plans.Temporary, IntPtr.Zero, IntPtr.Zero, name, (uint)name.Length),
                "Название схемы");
            foreach (var setting in MinimumState)
                Set(setting, Math.Min(5, Read(_plans.Temporary, setting)));
            Apply(initial);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Apply(FrequencyLimit limit)
    {
        var expected = _activated ? _plans.Temporary : _plans.Original;
        EnsureActive(expected);
        foreach (var setting in Frequency)
            Set(setting, (uint)limit.MHz);

        if (!_activated || Current.Boost != limit.Boost)
        {
            foreach (var setting in MaximumState)
                Set(setting, limit.Boost ? 100u : 60u);
            Set(Boost, limit.Boost ? 1u : 0u);
        }

        EnsureActive(expected);
        SetActive(_plans.Temporary);
        Current = limit;
        _activated = true;
    }

    private static void EnsureActive(Guid expected)
    {
        if (ActivePlan() != expected)
            throw new InvalidOperationException("Схема питания была переключена в Windows. Управление остановлено.");
    }

    public void Dispose()
    {
        if (_restored)
            return;
        Restore(_plans, _journal);
        _restored = true;
    }

    public static void Recover(string journal)
    {
        if (!File.Exists(journal))
            return;

        var plans = JsonSerializer.Deserialize<PlanPair>(File.ReadAllText(journal))
            ?? throw new InvalidDataException("Файл восстановления схемы питания пуст.");
        if (plans.Original == Guid.Empty || plans.Temporary == Guid.Empty || plans.Original == plans.Temporary)
            throw new InvalidDataException("Файл восстановления схемы питания повреждён.");
        Restore(plans, journal);
    }

    private static void SaveJournal(string path, PlanPair plans)
    {
        var temp = path + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(stream, plans);
            stream.Flush(flushToDisk: true);
        }
        File.Move(temp, path, overwrite: false);
    }

    private static void Restore(PlanPair plans, string journal)
    {
        if (ActivePlan() == plans.Temporary)
            SetActive(plans.Original);

        var result = PowerDeleteScheme(IntPtr.Zero, plans.Temporary);
        if (result is not (0 or 2 or 1168))
            Check(result, "Удаление временной схемы");
        File.Delete(journal);
    }

    private void Set(Guid setting, uint value) =>
        Check(PowerWriteACValueIndex(IntPtr.Zero, _plans.Temporary, Processor, setting, value),
            "Запись параметра схемы питания");

    internal static uint Read(Guid scheme, Guid setting)
    {
        Check(PowerReadACValueIndex(IntPtr.Zero, scheme, Processor, setting, out var value),
            "Чтение параметра схемы питания");
        return value;
    }

    internal static Guid ActivePlan()
    {
        Check(PowerGetActiveScheme(IntPtr.Zero, out var pointer), "Чтение активной схемы");
        try { return Marshal.PtrToStructure<Guid>(pointer); }
        finally { LocalFree(pointer); }
    }

    private static void SetActive(Guid scheme) =>
        Check(PowerSetActiveScheme(IntPtr.Zero, scheme), "Переключение схемы питания");

    private static void Duplicate(PlanPair plans)
    {
        var memory = Marshal.AllocHGlobal(Marshal.SizeOf<Guid>());
        try
        {
            Marshal.StructureToPtr(plans.Temporary, memory, false);
            var pointer = memory;
            Check(PowerDuplicateScheme(IntPtr.Zero, plans.Original, ref pointer), "Копирование схемы питания");
        }
        finally { Marshal.FreeHGlobal(memory); }
    }

    private static void Check(uint result, string operation)
    {
        if (result != 0)
            throw new Win32Exception((int)result, $"{operation} — {new Win32Exception((int)result).Message} ({result})");
    }

    private sealed record PlanPair(Guid Original, Guid Temporary);

    [DllImport("powrprof.dll")]
    private static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);

    [DllImport("powrprof.dll")]
    private static extern uint PowerDuplicateScheme(IntPtr root, in Guid source, ref IntPtr destination);

    [DllImport("powrprof.dll")]
    private static extern uint PowerSetActiveScheme(IntPtr root, in Guid scheme);

    [DllImport("powrprof.dll")]
    private static extern uint PowerDeleteScheme(IntPtr root, in Guid scheme);

    [DllImport("powrprof.dll")]
    private static extern uint PowerWriteFriendlyName(IntPtr root, in Guid scheme, IntPtr subgroup,
        IntPtr setting, byte[] buffer, uint size);

    [DllImport("powrprof.dll")]
    private static extern uint PowerWriteACValueIndex(IntPtr root, in Guid scheme, in Guid subgroup,
        in Guid setting, uint value);

    [DllImport("powrprof.dll")]
    private static extern uint PowerReadACValueIndex(IntPtr root, in Guid scheme, in Guid subgroup,
        in Guid setting, out uint value);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);
}
