using static GameThermal80.DashboardTheme;

namespace GameThermal80;

internal sealed class SettingsWindow : Form
{
    public SettingsWindow(AppSettings initial, Func<AppSettings, Task> apply)
    {
        Text = "Настройки · Game Thermal 80";
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = MaximizeBox = ShowInTaskbar = false;
        ClientSize = new(625, 485);
        Font = new("Segoe UI", 10);
        ForeColor = Ink;
        BackColor = Background;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new(20, 17, 20, 12), RowCount = 7, ColumnCount = 1
        };
        layout.RowStyles.Add(new(SizeType.Absolute, 44));
        Controls.Add(layout);
        layout.Controls.Add(new Label
        {
            Text = "Настройки", AutoSize = true, Font = new("Segoe UI", 19, FontStyle.Bold)
        });

        ToggleSwitch Add(string title, string description, bool value)
        {
            layout.RowStyles.Add(new(SizeType.Percent, 20));
            var row = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, Padding = new(12, 7, 12, 7), BackColor = Surface,
                ColumnCount = 2, RowCount = 1, Margin = new(0, 0, 0, 6)
            };
            row.ColumnStyles.Add(new(SizeType.Percent, 100));
            row.ColumnStyles.Add(new(SizeType.AutoSize));
            row.RowStyles.Add(new(SizeType.Percent, 100));
            var labels = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            labels.Controls.Add(new Label { Text = title, AutoSize = true, Font = new("Segoe UI", 10, FontStyle.Bold) });
            labels.Controls.Add(new Label { Text = description, AutoSize = true, ForeColor = Muted, Font = new("Segoe UI", 9) });
            var toggle = new ToggleSwitch { Checked = value, AccessibleName = title, Anchor = AnchorStyles.Right };
            row.Controls.Add(labels, 0, 0);
            row.Controls.Add(toggle, 1, 0);
            layout.Controls.Add(row);
            return toggle;
        }

        var startup = Add("Запускать вместе с Windows", "После входа в Windows окно останется в области уведомлений.", initial.LaunchWithWindows);
        var enable = Add("Сразу включать регулирование", "Включает регулятор при открытии Game Thermal 80.", initial.AutoEnable);
        var elevated = Add("Запускать от администратора", "Для настройки запуска с Windows может потребоваться подтверждение UAC.", initial.RunElevated);
        var log = Add("Записывать журнал CSV", "При выключении опрос датчиков продолжится без записи в файл.", initial.WriteCsv);
        var games = Add("Автоматически добавлять игры", "Добавляет активные .exe из библиотек Steam, Epic, Xbox и GOG.", initial.AutoAddGames);

        layout.RowStyles.Add(new(SizeType.Absolute, 44));
        var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        var save = new Button
        {
            Text = "Сохранить", AutoSize = true, MinimumSize = new(115, 34), FlatStyle = FlatStyle.Flat,
            BackColor = Accent, ForeColor = Background
        };
        save.FlatAppearance.BorderSize = 0;
        var cancel = new Button { Text = "Отмена", AutoSize = true, MinimumSize = new(93, 34), DialogResult = DialogResult.Cancel,
            FlatStyle = FlatStyle.Flat, BackColor = Surface, ForeColor = Ink };
        footer.Controls.AddRange([save, cancel]);
        layout.Controls.Add(footer);
        AcceptButton = save;
        CancelButton = cancel;
        var saving = false;
        FormClosing += (_, args) => { if (saving && args.CloseReason == CloseReason.UserClosing) args.Cancel = true; };
        save.Click += async (_, _) =>
        {
            var next = initial with
            {
                LaunchWithWindows = startup.Checked, AutoEnable = enable.Checked, RunElevated = elevated.Checked,
                WriteCsv = log.Checked, AutoAddGames = games.Checked
            };
            saving = true;
            layout.Enabled = false;
            try
            {
                await apply(next);
                saving = false;
                DialogResult = DialogResult.OK;
            }
            catch (Exception error)
            {
                MessageBox.Show(this, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally { saving = false; layout.Enabled = true; }
        };
    }

    protected override void OnHandleCreated(EventArgs args)
    {
        base.OnHandleCreated(args);
        ApplyDarkCaption(Handle);
    }

    private sealed class ToggleSwitch : CheckBox
    {
        public ToggleSwitch()
        {
            AutoSize = false;
            Size = new(49, 28);
            Cursor = Cursors.Hand;
            CheckedChanged += (_, _) => Invalidate();
            GotFocus += (_, _) => Invalidate();
            LostFocus += (_, _) => Invalidate();
        }

        protected override void OnPaint(PaintEventArgs args)
        {
            var canvas = args.Graphics;
            canvas.Clear(Surface);
            canvas.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var height = Height - 8;
            var y = (Height - height) / 2;
            using var track = new Pen(Checked ? Accent : Border, height)
            {
                StartCap = System.Drawing.Drawing2D.LineCap.Round,
                EndCap = System.Drawing.Drawing2D.LineCap.Round
            };
            var left = height / 2 + 2;
            var right = Width - left;
            canvas.DrawLine(track, left, Height / 2f, right, Height / 2f);
            using var knob = new SolidBrush(Checked ? Background : Ink);
            var x = Checked ? right : left;
            canvas.FillEllipse(knob, x - height / 2 + 3, y + 3, height - 6, height - 6);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(canvas, ClientRectangle, Ink, Surface);
        }
    }
}
