using LibreHardwareMonitor.Hardware;

namespace GameThermal80;

internal sealed class CpuTelemetry : IDisposable
{
    private readonly Computer _computer = new() { IsCpuEnabled = true };
    private readonly IHardware _processor;

    public CpuTelemetry()
    {
        try
        {
            _computer.Open();
            _processor = _computer.Hardware.FirstOrDefault(cpu => cpu.HardwareType == HardwareType.Cpu)
                ?? throw new InvalidOperationException("LibreHardwareMonitor не обнаружил процессор.");
        }
        catch
        {
            _computer.Close();
            throw;
        }
    }

    public CpuSample Read()
    {
        _processor.Update();
        var sensors = _processor.Sensors;
        double? ReadSensor(SensorType type, string name, float min, float max) =>
            sensors.FirstOrDefault(s => s.SensorType == type && s.Name == name)?.Value is float value
                && float.IsFinite(value) && value >= min && value <= max ? value : null;

        var clock = sensors
            .Where(s => s.SensorType == SensorType.Clock && s.Name != "Bus Speed"
                && s.Value is > 100 and < 7000)
            .Select(s => (double?)s.Value)
            .DefaultIfEmpty()
            .Max();

        return new(ReadSensor(SensorType.Temperature, "CPU Package", 1, 115),
            ReadSensor(SensorType.Power, "CPU Package", 0, 200),
            ReadSensor(SensorType.Load, "CPU Total", 0, 100), clock);
    }

    public void Dispose() => _computer.Close();
}
