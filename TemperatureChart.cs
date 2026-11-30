using System.Drawing.Drawing2D;
using static GameThermal80.DashboardTheme;

namespace GameThermal80;

internal sealed class TemperatureChart : Control
{
    private const int Capacity = 60;
    private readonly Queue<double?> _samples = new();

    public TemperatureChart()
    {
        DoubleBuffered = true;
        BackColor = Surface;
        Font = new("Segoe UI", 9);
        AccessibleName = "График температуры CPU Package за последнюю минуту";
    }

    public void Append(double? temperature, bool repaint)
    {
        if (_samples.Count == Capacity)
            _samples.Dequeue();
        _samples.Enqueue(temperature);
        if (repaint)
            Invalidate();
    }

    public void Reset()
    {
        _samples.Clear();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var scale = DeviceDpi / 96f;
        var points = _samples.ToArray();
        var low = Math.Min(40, Math.Floor(points.OfType<double>().DefaultIfEmpty(40).Min() / 10) * 10);
        var high = Math.Max(100, Math.Ceiling(points.OfType<double>().DefaultIfEmpty(100).Max() / 10) * 10);
        var plot = RectangleF.FromLTRB(40 * scale, 13 * scale, Width - 13 * scale, Height - 23 * scale);
        if (plot.Width <= 0 || plot.Height <= 0)
            return;

        float Y(double value) => plot.Bottom - (float)((value - low) / (high - low)) * plot.Height;
        using var grid = new Pen(Border, scale);
        using var target = new Pen(Alert, scale) { DashStyle = DashStyle.Dash };
        using var trace = new Pen(Accent, 2 * scale) { LineJoin = LineJoin.Round };
        using var markers = new SolidBrush(Accent);
        using var text = new SolidBrush(Muted);
        using var goal = new SolidBrush(Alert);
        foreach (var level in new[] { low, 60, (double)ThermalControl.Target, high })
        {
            var y = Y(level);
            var isTarget = level == ThermalControl.Target;
            graphics.DrawLine(isTarget ? target : grid, plot.Left, y, plot.Right, y);
            graphics.DrawString($"{level:0}°", Font, isTarget ? goal : text, 3 * scale, y - Font.Height / 2f);
        }

        PointF? previous = null;
        for (var i = 0; i < points.Length; i++)
        {
            if (points[i] is not double value)
            {
                previous = null;
                continue;
            }

            var x = plot.Right - (float)(points.Length - 1 - i) * plot.Width / (Capacity - 1);
            var current = new PointF(x, Y(value));
            if (previous is PointF point)
                graphics.DrawLine(trace, point, current);
            if (previous is null || i == points.Length - 1)
                graphics.FillEllipse(markers, current.X - 3 * scale, current.Y - 3 * scale, 6 * scale, 6 * scale);
            previous = current;
        }

        graphics.DrawString("−59 с", Font, text, plot.Left, plot.Bottom + 3 * scale);
        const string now = "сейчас";
        graphics.DrawString(now, Font, text, plot.Right - graphics.MeasureString(now, Font).Width, plot.Bottom + 3 * scale);
    }
}
