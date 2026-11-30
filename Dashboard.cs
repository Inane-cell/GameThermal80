using System.ComponentModel;
using System.Diagnostics;
using static GameThermal80.DashboardTheme;

namespace GameThermal80;

internal sealed class Dashboard : Form
{
    private readonly string _folder;
    private readonly string _journal;
    private readonly string _settings;
    private readonly Icon _appIcon;
    private readonly Bitmap _brandImage;
    private readonly NotifyIcon _tray;
    private readonly ContextMenuStrip _trayMenu;
    private readonly System.Windows.Forms.Timer _discovery = new() { Interval = 2000 };
    private readonly bool _windowsStartup;
    private AppSettings _preferences = new();
    private readonly Button _start = Command("Включить", primary: true);
    private readonly Button _stop = Command("Остановить");
    private readonly Button _add = Command("Добавить .exe");
    private readonly Button _remove = Command("Удалить");
    private readonly Button _elevate = Command("Запуск от администратора");
    private readonly CheckBox _all = new() { Text = "Регулировать при любой нагрузке от сети", AutoSize = true };
    private readonly ListBox _games = new()
    {
        IntegralHeight = false, Dock = DockStyle.Fill, BorderStyle = BorderStyle.None,
        BackColor = Raised, ForeColor = Ink
    };
    private readonly Label _status = Caption("Выключено", 11, Muted, FontStyle.Bold);
    private readonly Label _limit = Caption("Лимит —", 10, Muted, FontStyle.Bold);
    private readonly Label _temperature = Caption("—", 23, Accent, FontStyle.Bold);
    private readonly Label _power = MetricValue();
    private readonly Label _load = MetricValue();
    private readonly Label _clock = MetricValue();
    private readonly TemperatureChart _chart = new() { Dock = DockStyle.Fill };
    private CancellationTokenSource? _cancellation;
    private Task? _session;
    private MonitorStatus? _latest;
    private bool _exitRequested;
    private bool _closing;
    private bool _loading;
    private bool _recoveryPending;

    public Dashboard(string folder, bool windowsStartup = false)
    {
        _folder = folder;
        _windowsStartup = windowsStartup;
        _journal = Path.Combine(folder, "power-session.json");
        _settings = Path.Combine(folder, "settings.json");
        Text = WindowActivation.Title;
        using var iconStream = typeof(Dashboard).Assembly.GetManifestResourceStream("GameThermal80.AppIcon.ico")
            ?? throw new InvalidOperationException("Ресурс значка приложения отсутствует.");
        _appIcon = new Icon(iconStream, 32, 32);
        using var brandIcon = new Icon(_appIcon, 64, 64);
        _brandImage = brandIcon.ToBitmap();
        Icon = _appIcon;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new(932, 710);
        MinimumSize = new(865, 650);
        Font = new("Segoe UI", 10);
        ForeColor = Ink;
        BackColor = Background;

        _trayMenu = new ContextMenuStrip();
        _trayMenu.Items.Add("Открыть окно", null, (_, _) => ShowDashboard());
        _trayMenu.Items.Add(new ToolStripSeparator());
        _trayMenu.Items.Add("Выйти", null, (_, _) => ExitApplication());
        _tray = new NotifyIcon { Icon = _appIcon, ContextMenuStrip = _trayMenu, Text = Text };
        _tray.MouseDoubleClick += (_, args) =>
        {
            if (args.Button == MouseButtons.Left) ShowDashboard();
        };

        BuildLayout();
        _elevate.Visible = !StartupRegistration.IsAdministrator;
        LoadSettings();
        Recover();
        UpdateButtons();

        _start.Click += (_, _) => StartSession();
        _stop.Click += (_, _) => _cancellation?.Cancel();
        _add.Click += (_, _) => AddGame();
        _remove.Click += (_, _) => RemoveGame();
        _elevate.Click += (_, _) => Elevate();
        _games.SelectedIndexChanged += (_, _) => UpdateButtons();
        _discovery.Tick += (_, _) => DiscoverGame();
        _all.CheckedChanged += (_, _) =>
        {
            if (!_loading) SaveSettings();
            UpdateButtons();
        };
        FormClosing += CloseDashboard;
    }

    protected override void OnHandleCreated(EventArgs args)
    {
        base.OnHandleCreated(args);
        ApplyDarkCaption(Handle);
        WindowActivation.AllowShortcutActivation(Handle);
    }

    protected override void OnShown(EventArgs args)
    {
        base.OnShown(args);
        _tray.Visible = true;
        if (_windowsStartup)
            Hide();
        _discovery.Enabled = _preferences.AutoAddGames;
        if (_preferences.AutoEnable)
            StartSession();
    }

    protected override void WndProc(ref Message message)
    {
        if (WindowActivation.ShowMessage != 0 && message.Msg == WindowActivation.ShowMessage)
        {
            ShowDashboard();
            return;
        }
        base.WndProc(ref message);
    }

    protected override void Dispose(bool disposing)
    {
        var releaseResources = disposing && !IsDisposed;
        if (releaseResources)
        {
            _tray?.Dispose();
            _trayMenu?.Dispose();
            _discovery?.Dispose();
        }
        base.Dispose(disposing);
        if (releaseResources)
        {
            _brandImage?.Dispose();
            _appIcon?.Dispose();
        }
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel { ColumnCount = 1, RowCount = 6, Dock = DockStyle.Fill, Padding = new(24, 18, 24, 14) };
        root.RowStyles.Add(new(SizeType.Absolute, 76));
        root.RowStyles.Add(new(SizeType.Absolute, 58));
        root.RowStyles.Add(new(SizeType.Absolute, 98));
        root.RowStyles.Add(new(SizeType.Percent, 62));
        root.RowStyles.Add(new(SizeType.Percent, 38));
        root.RowStyles.Add(new(SizeType.Absolute, 53));
        Controls.Add(root);

        var header = new TableLayoutPanel { ColumnCount = 4, RowCount = 1, Dock = DockStyle.Fill, Margin = Padding.Empty };
        header.ColumnStyles.Add(new(SizeType.Absolute, 69));
        header.ColumnStyles.Add(new(SizeType.Percent, 100));
        header.ColumnStyles.Add(new(SizeType.AutoSize));
        header.ColumnStyles.Add(new(SizeType.AutoSize));
        header.Controls.Add(new PictureBox
        {
            Image = _brandImage, SizeMode = PictureBoxSizeMode.Zoom, Size = new(54, 54),
            Margin = new(0, 2, 0, 0), Anchor = AnchorStyles.Top | AnchorStyles.Left
        }, 0, 0);
        var title = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, Margin = Padding.Empty
        };
        title.Controls.Add(Caption(WindowActivation.Title, 24, Ink, FontStyle.Bold));
        title.Controls.Add(Caption("Управление температурой процессора", 10, Muted));
        var target = Caption($"Цель  {ThermalControl.Target} °C", 12, Accent, FontStyle.Bold);
        target.BackColor = AccentSurface;
        target.Padding = new(13, 7, 13, 7);
        target.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        target.Margin = new(0, 12, 0, 0);
        header.Controls.Add(title, 1, 0);
        header.Controls.Add(target, 2, 0);
        var settingsButton = Command("⚙");
        settingsButton.AccessibleName = "Настройки";
        settingsButton.Font = new("Segoe UI Symbol", 13);
        settingsButton.Padding = new(8, 0, 8, 0);
        settingsButton.Margin = new(8, 12, 0, 0);
        settingsButton.Click += (_, _) => OpenSettings();
        header.Controls.Add(settingsButton, 3, 0);
        root.Controls.Add(header, 0, 0);

        var statusArea = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill, Margin = new(0, 0, 0, 8) };
        statusArea.BackColor = Raised;
        statusArea.Padding = new(14, 0, 14, 0);
        statusArea.ColumnStyles.Add(new(SizeType.Percent, 100));
        statusArea.ColumnStyles.Add(new(SizeType.AutoSize));
        _status.Dock = DockStyle.Fill;
        _status.AutoSize = false;
        _status.AutoEllipsis = true;
        _status.TextAlign = ContentAlignment.MiddleLeft;
        _limit.Anchor = AnchorStyles.Right;
        statusArea.Controls.Add(_status, 0, 0);
        statusArea.Controls.Add(_limit, 1, 0);
        root.Controls.Add(statusArea, 0, 1);

        var metrics = new TableLayoutPanel { ColumnCount = 4, RowCount = 1, Dock = DockStyle.Fill, Margin = new(0, 0, 0, 8) };
        for (var index = 0; index < 4; index++)
            metrics.ColumnStyles.Add(new(SizeType.Percent, 25));
        metrics.Controls.Add(Metric("CPU Package", _temperature), 0, 0);
        metrics.Controls.Add(Metric("Мощность пакета", _power), 1, 0);
        metrics.Controls.Add(Metric("Загрузка ЦП", _load), 2, 0);
        var last = Metric("Пиковая частота ядер", _clock);
        last.Margin = Padding.Empty;
        metrics.Controls.Add(last, 3, 0);
        root.Controls.Add(metrics, 0, 2);

        var trend = new TableLayoutPanel
        {
            ColumnCount = 1, RowCount = 2, Dock = DockStyle.Fill, BackColor = Surface,
            Margin = new(0, 0, 0, 8), Padding = new(14, 11, 14, 6)
        };
        trend.RowStyles.Add(new(SizeType.Absolute, 27));
        trend.RowStyles.Add(new(SizeType.Percent, 100));
        trend.Controls.Add(Caption("Температура за последнюю минуту", 11, Ink, FontStyle.Bold), 0, 0);
        trend.Controls.Add(_chart, 0, 1);
        root.Controls.Add(trend, 0, 3);

        var library = new TableLayoutPanel
        {
            ColumnCount = 2, RowCount = 3, Dock = DockStyle.Fill, BackColor = Surface,
            Margin = Padding.Empty, Padding = new(14, 10, 14, 8)
        };
        library.ColumnStyles.Add(new(SizeType.Percent, 100));
        library.ColumnStyles.Add(new(SizeType.AutoSize));
        library.RowStyles.Add(new(SizeType.Absolute, 24));
        library.RowStyles.Add(new(SizeType.Percent, 100));
        library.RowStyles.Add(new(SizeType.Absolute, 28));
        library.Controls.Add(Caption("Игры", 11, Ink, FontStyle.Bold), 0, 0);
        _games.AccessibleName = "Исполняемые файлы игр";
        library.Controls.Add(_games, 0, 1);
        var gameActions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Margin = new(8, 3, 0, 0) };
        gameActions.Controls.AddRange([_add, _remove]);
        library.Controls.Add(gameActions, 1, 1);
        _all.Anchor = AnchorStyles.Left;
        library.Controls.Add(_all, 0, 2);
        library.SetColumnSpan(_all, 2);
        root.Controls.Add(library, 0, 4);

        var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = new(0, 8, 0, 0), WrapContents = false };
        var driver = Command("Скачать PawnIO");
        driver.Click += (_, _) => Open("https://pawnio.eu/");
        var logs = Command("Журнал CSV");
        logs.Click += (_, _) =>
        {
            var directory = Path.Combine(_folder, "logs");
            try
            {
                Directory.CreateDirectory(directory);
                Open(directory);
            }
            catch (Exception error) { ShowError(error); }
        };
        footer.Controls.AddRange([_start, _stop, logs, driver, _elevate]);
        root.Controls.Add(footer, 0, 5);
    }

    private void Recover()
    {
        _recoveryPending = File.Exists(_journal);
        if (!_recoveryPending)
            return;
        try
        {
            WindowsPower.Recover(_journal);
            _recoveryPending = false;
            SetStatus("Предыдущая схема питания восстановлена");
        }
        catch (Exception error)
        {
            SetStatus("Не удалось восстановить схему питания", warning: true);
            ShowError(error);
        }
    }

    private void StartSession()
    {
        if (_cancellation is not null)
            return;
        if (!_all.Checked && _games.Items.Count == 0 && !_preferences.AutoAddGames)
        {
            SetStatus("Добавьте .exe игры или включите режим для всех нагрузок", warning: true);
            return;
        }

        _chart.Reset();
        _latest = null;
        _cancellation = new();
        SetStatus("Подключение к датчику CPU Package");
        var token = _cancellation.Token;
        var allLoads = _all.Checked;
        var progress = new Progress<MonitorStatus>(UpdateTelemetry);
        UpdateButtons();
        var worker = Task.Run(() => MonitorSession.Run(_folder, _journal, [], allLoads, progress, token,
            () => Volatile.Read(ref _preferences)));
        _session = FinishSession(worker, token);
    }

    private async Task FinishSession(Task worker, CancellationToken token)
    {
        Exception? failure = null;
        try
        {
            await worker;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error)
        {
            failure = error;
        }
        finally
        {
            _recoveryPending = File.Exists(_journal);
            _limit.Text = "Лимит —";
            _cancellation?.Dispose();
            _cancellation = null;
            UpdateButtons();
        }

        SetStatus(failure?.Message ?? "Выключено", warning: failure is not null);
        if (failure is not null)
        {
            if (Visible || _exitRequested)
                ShowError(failure);
            else
                _tray.ShowBalloonTip(5000, Text, failure.Message, ToolTipIcon.Warning);
        }
    }

    private void UpdateTelemetry(MonitorStatus status)
    {
        if (_cancellation is null || _closing)
            return;
        _latest = status;
        var repaint = Visible && WindowState != FormWindowState.Minimized;
        _chart.Append(status.Sample.Temperature, repaint);
        if (repaint)
            DisplayTelemetry(status);
    }

    private void DisplayTelemetry(MonitorStatus status)
    {
        var sample = status.Sample;
        _temperature.Text = Display(sample.Temperature, "0", "°C");
        _temperature.ForeColor = sample.Temperature >= ThermalControl.Target + 4 ? Alert : Accent;
        _power.Text = Display(sample.Power, "0.0", "Вт");
        _load.Text = Display(sample.Load, "0", "%");
        _clock.Text = Display(sample.Clock, "0", "МГц");
        _limit.Text = status.Limit is FrequencyLimit limit ? $"Лимит {limit.MHz} МГц" : "Лимит —";
        SetStatus(status.Text, status.Warning);
    }

    private void SetStatus(string text, bool warning = false)
    {
        _status.Text = text;
        _status.ForeColor = warning ? Alert : _cancellation is null ? Muted : Accent;
    }

    private void ShowDashboard()
    {
        if (_exitRequested)
            return;
        if (!Visible)
            Show();
        if (WindowState == FormWindowState.Minimized)
            WindowState = FormWindowState.Normal;
        if (_cancellation is not null && _latest is MonitorStatus latest)
            DisplayTelemetry(latest);
        Activate();
    }

    private void ExitApplication()
    {
        _exitRequested = true;
        Close();
    }

    private async void CloseDashboard(object? sender, FormClosingEventArgs args)
    {
        if (!_exitRequested && args.CloseReason == CloseReason.UserClosing)
        {
            args.Cancel = true;
            Hide();
            return;
        }

        _exitRequested = true;
        if (_closing && args.CloseReason is not (CloseReason.WindowsShutDown or CloseReason.TaskManagerClosing))
        {
            args.Cancel = true;
            return;
        }
        if (_cancellation is null || _session is not Task session ||
            args.CloseReason is CloseReason.WindowsShutDown or CloseReason.TaskManagerClosing)
        {
            _cancellation?.Cancel();
            return;
        }

        args.Cancel = true;
        _closing = true;
        _cancellation?.Cancel();
        await session;
        _closing = false;
        if (!IsDisposed)
            Close();
    }

    private void AddGame()
    {
        using var picker = new OpenFileDialog
        {
            Filter = "Исполняемые файлы (*.exe)|*.exe",
            Title = "Выберите .exe игры",
            CheckFileExists = true,
            Multiselect = true
        };
        if (picker.ShowDialog(this) != DialogResult.OK)
            return;

        AddGames(picker.FileNames.Select(Path.GetFileName));
        UpdateButtons();
    }

    private void DiscoverGame()
    {
        if (GameDiscovery.ForegroundGame() is string game)
            AddGames([game]);
    }

    private void AddGames(IEnumerable<string?> candidates)
    {
        var count = _games.Items.Count;
        foreach (var game in candidates)
        {
            if (IsGameName(game) && !_games.Items.Cast<string>().Contains(game!, StringComparer.OrdinalIgnoreCase))
                _games.Items.Add(game!);
        }
        if (_games.Items.Count != count)
            SaveSettings();
    }

    private void RemoveGame()
    {
        if (_games.SelectedIndex >= 0)
        {
            _games.Items.RemoveAt(_games.SelectedIndex);
            SaveSettings();
        }
        UpdateButtons();
    }

    private void LoadSettings()
    {
        if (!File.Exists(_settings))
            return;
        _loading = true;
        try
        {
            var settings = AppSettings.Load(_settings);
            _all.Checked = settings.AllLoads;
            foreach (var game in (settings.Games ?? []).Where(IsGameName).Distinct(StringComparer.OrdinalIgnoreCase))
                _games.Items.Add(game);
            _preferences = settings with { Games = _games.Items.Cast<string>().ToArray() };
        }
        catch (Exception error) { ShowError(error); }
        finally { _loading = false; }
    }

    private void SaveSettings()
    {
        try
        {
            var next = _preferences with { AllLoads = _all.Checked, Games = _games.Items.Cast<string>().ToArray() };
            next.Save(_settings);
            Volatile.Write(ref _preferences, next);
        }
        catch (Exception error) { ShowError(error); }
    }

    private void OpenSettings()
    {
        _discovery.Stop();
        try
        {
            using var dialog = new SettingsWindow(_preferences, ApplyPreferences);
            dialog.ShowDialog(this);
        }
        finally { _discovery.Enabled = _preferences.AutoAddGames; }
    }

    private async Task ApplyPreferences(AppSettings next)
    {
        var previous = _preferences;
        await Task.Run(() => StartupRegistration.Apply(previous, next));
        try { next.Save(_settings); }
        catch
        {
            await Task.Run(() => StartupRegistration.Apply(next, previous));
            throw;
        }
        Volatile.Write(ref _preferences, next);
    }

    private static bool IsGameName(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.IndexOfAny(Path.GetInvalidFileNameChars()) == -1
        && Path.GetFileNameWithoutExtension(value).Length > 0
        && string.Equals(Path.GetExtension(value), ".exe", StringComparison.OrdinalIgnoreCase);

    private void UpdateButtons()
    {
        var running = _cancellation is not null;
        _start.Enabled = !running;
        _stop.Enabled = running;
        _add.Enabled = !running;
        _remove.Enabled = !running && _games.SelectedIndex >= 0;
        _all.Enabled = !running;
        _elevate.Enabled = !running;
        _tray.Text = running ? "Game Thermal 80 · Регулирование включено" : "Game Thermal 80 · Регулирование выключено";
        _start.Text = _recoveryPending && !running ? "Восстановить и включить" : "Включить";
    }

    private void Elevate()
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!)
            {
                UseShellExecute = true,
                Verb = "runas",
                Arguments = "--restart-elevated " + Environment.ProcessId
            })?.Dispose();
            ExitApplication();
        }
        catch (Win32Exception error) when (error.NativeErrorCode == 1223) { /* UAC was canceled. */ }
        catch (Exception error) { ShowError(error); }
    }

    private void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose(); }
        catch (Exception error) { ShowError(error); }
    }

    private void ShowError(Exception error) =>
        MessageBox.Show(Visible ? this : null, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);

    private static string Display(double? value, string format, string unit) =>
        value is double number ? $"{number.ToString(format)} {unit}" : "—";

    private static Label Caption(string text, float size, Color color, FontStyle style = FontStyle.Regular) =>
        new() { Text = text, AutoSize = true, ForeColor = color, Font = new("Segoe UI", size, style) };

    private static Label MetricValue() => Caption("—", 23, Ink, FontStyle.Bold);

    private static Control Metric(string caption, Label value)
    {
        var card = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, BackColor = Surface, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, Margin = new(0, 0, 8, 0), Padding = new(12, 10, 8, 0)
        };
        card.Controls.Add(Caption(caption, 9, Muted));
        card.Controls.Add(value);
        return card;
    }

    private static Button Command(string text, bool primary = false)
    {
        var button = new DashboardButton
        {
            Text = text, AutoSize = true, MinimumSize = new(0, 35), Padding = new(11, 2, 11, 2),
            Margin = new(0, 0, 7, 0), FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false,
            BackColor = Surface, ForeColor = Ink
        };
        button.FlatAppearance.BorderColor = Border;
        button.FlatAppearance.MouseOverBackColor = Raised;
        button.FlatAppearance.MouseDownBackColor = Border;
        if (primary)
        {
            button.BackColor = Accent;
            button.ForeColor = Background;
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(158, 255, 228);
            button.FlatAppearance.MouseDownBackColor = Color.FromArgb(99, 209, 180);
        }
        return button;
    }

    private sealed class DashboardButton : Button
    {
        protected override void OnPaint(PaintEventArgs args)
        {
            if (Enabled)
            {
                base.OnPaint(args);
                return;
            }

            args.Graphics.Clear(Surface);
            ControlPaint.DrawBorder(args.Graphics, ClientRectangle, Border, ButtonBorderStyle.Solid);
            TextRenderer.DrawText(args.Graphics, Text, Font, ClientRectangle, Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

}
