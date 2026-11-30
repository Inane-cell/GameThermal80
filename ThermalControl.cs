namespace GameThermal80;

internal readonly record struct CpuSample(double? Temperature, double? Power, double? Load, double? Clock);
internal readonly record struct FrequencyLimit(int MHz, bool Boost);

internal sealed class ThermalControl
{
    public const int Target = 80;
    public const int Minimum = 1200;
    public const int Maximum = 4500;
    public static readonly FrequencyLimit ProtectiveLimit = new(Minimum, false);

    private double? _temperature;
    private double? _power;
    private int _coolSeconds;
    private int _settleSeconds;
    private bool _protective;

    public FrequencyLimit Next(FrequencyLimit current, CpuSample sample, bool restart)
    {
        if (sample.Temperature is not double temperature || temperature >= Target + 6)
        {
            _temperature = null;
            _power = null;
            _coolSeconds = 0;
            _settleSeconds = 0;
            _protective = true;
            return ProtectiveLimit;
        }

        if (restart && !_protective)
        {
            _temperature = null;
            _power = null;
            _coolSeconds = 0;
            _settleSeconds = 3;
            var start = temperature switch
            {
                >= Target + 2 => 1700,
                >= Target - 2 => 2300,
                >= Target - 8 => 2900,
                _ => 3300
            };
            return new(Math.Min(current.MHz, start), true);
        }

        var smoothed = _temperature is double old ? 0.55 * old + 0.45 * temperature : temperature;
        var rise = smoothed - (_temperature ?? smoothed);
        var powerRise = sample.Power is double watts && _power is double previous ? watts - previous : 0;
        _temperature = smoothed;
        _power = sample.Power;

        if (_protective)
        {
            _coolSeconds = temperature <= Target - 5 ? _coolSeconds + 1 : 0;
            if (_coolSeconds < 5)
                return ProtectiveLimit;

            _protective = false;
            _coolSeconds = 0;
            _settleSeconds = 3;
            return new(Minimum, true);
        }

        var loadIncreased = powerRise >= 8 || sample.Load is >= 65;
        var predicted = Math.Max(temperature, smoothed) + Math.Clamp(rise, 0, 3) * (loadIncreased ? 1.6 : 1.1);

        var decrease = temperature switch
        {
            >= Target + 4 => 700,
            >= Target + 2 => 400,
            _ when predicted >= Target + 1.5 && (_settleSeconds <= 0 || rise >= 1.2) => 200,
            _ => 0
        };
        if (decrease != 0)
        {
            _coolSeconds = 0;
            _settleSeconds = 2;
            return new(Math.Max(Minimum, current.MHz - decrease), true);
        }

        _settleSeconds = Math.Max(0, _settleSeconds - 1);
        var cool = predicted <= Target - 1 && rise < 0.6;
        _coolSeconds = cool ? _coolSeconds + 1 : 0;
        if (_settleSeconds > 0 || _coolSeconds < 4 || current.MHz >= Maximum)
            return current;

        _coolSeconds = 0;
        _settleSeconds = 2;
        var increase = predicted <= Target - 10 ? 300 : predicted <= Target - 5 ? 200 : 100;
        return new(Math.Min(Maximum, current.MHz + increase), true);
    }
}
