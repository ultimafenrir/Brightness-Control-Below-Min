using BrightnessController.Backend;
using BrightnessController.UX;
using System.Runtime.InteropServices;

namespace BrightnessController.UI;

public sealed class BrightnessMainForm : Form
{
    private const int WmHotkey = 0x0312;
    private const int DimHotkeyId = 1;
    private const int BrightenHotkeyId = 2;
    private const uint ModControl = 0x0002;
    private const uint ModAlt = 0x0001;
    private const uint VkDown = 0x28;
    private const uint VkUp = 0x26;

    private readonly GammaRampController _controller = new();
    private readonly TrackBar _brightnessBar = new();
    private readonly Label _levelLabel = new();
    private readonly NotifyIcon _trayIcon;
    private readonly ContextMenuStrip _trayMenu = new();
    private bool _exiting;
    private string? _lastErrorMessage;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(nint window, int id);

    public BrightnessMainForm()
    {
        Text = "Brightness Controller";
        Size = new Size(430, 350);
        MinimumSize = new Size(430, 350);
        MaximumSize = new Size(430, 350);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        BackColor = AppTheme.Surface;
        ForeColor = AppTheme.Text;
        Font = AppTheme.BodyFont;

        _controller.OperationFailed += message =>
            BeginInvoke(() => ShowError(message));

        BuildUi();
        _trayMenu.Items.Add("Open", null, (_, _) => ShowWindow());
        _trayMenu.Items.Add(new ToolStripSeparator());
        _trayMenu.Items.Add("Exit", null, (_, _) => ExitApplication());
        _trayIcon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "Brightness Controller",
            Visible = true,
            ContextMenuStrip = _trayMenu
        };
        _trayIcon.DoubleClick += (_, _) => ShowWindow();
        Application.ApplicationExit += (_, _) => RestoreNormal();
    }

    private void BuildUi()
    {
        var title = new Label
        {
            Text = "Screen brightness",
            Font = AppTheme.HeadingFont,
            ForeColor = AppTheme.Text,
            AutoSize = true,
            Location = new Point(28, 24)
        };

        var subtitle = new Label
        {
            Text = "Gamma control for all connected monitors",
            ForeColor = AppTheme.MutedText,
            AutoSize = true,
            Location = new Point(30, 61)
        };

        var card = new Panel
        {
            BackColor = AppTheme.SurfaceElevated,
            Location = new Point(28, 96),
            Size = new Size(358, 126)
        };

        var levelCaption = new Label
        {
            Text = "Level",
            ForeColor = AppTheme.MutedText,
            AutoSize = true,
            Location = new Point(18, 17)
        };

        _levelLabel.Text = "100%";
        _levelLabel.ForeColor = AppTheme.Text;
        _levelLabel.Font = new Font("Segoe UI Semibold", 12f, FontStyle.Bold);
        _levelLabel.AutoSize = true;
        _levelLabel.Location = new Point(286, 14);

        _brightnessBar.Minimum = 5;
        _brightnessBar.Maximum = 100;
        _brightnessBar.TickFrequency = 5;
        _brightnessBar.SmallChange = 5;
        _brightnessBar.LargeChange = 10;
        _brightnessBar.Value = 100;
        _brightnessBar.Location = new Point(14, 50);
        _brightnessBar.Size = new Size(330, 45);
        _brightnessBar.ValueChanged += (_, _) => ApplyLevel();

        var hint = new Label
        {
            Text = "Ctrl+Alt+Down dim  ·  Ctrl+Alt+Up brighten",
            ForeColor = AppTheme.MutedText,
            AutoSize = true,
            Location = new Point(18, 98)
        };

        card.Controls.AddRange([levelCaption, _levelLabel, _brightnessBar, hint]);

        var resetButton = CreateButton("Restore normal", 28, 242, 358);
        resetButton.Click += (_, _) => SetLevel(100);

        Controls.AddRange([title, subtitle, card, resetButton]);
    }

    private Button CreateButton(string text, int x, int y, int width)
    {
        var button = new Button
        {
            Text = text,
            Location = new Point(x, y),
            Size = new Size(width, 44),
            FlatStyle = FlatStyle.Flat,
            BackColor = AppTheme.Accent,
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 9f, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = AppTheme.AccentHover;
        return button;
    }

    private void ApplyLevel()
    {
        var level = _brightnessBar.Value;
        _levelLabel.Text = $"{level}%";
        _controller.Apply(level / 100d);
    }

    private void SetLevel(int level)
    {
        _brightnessBar.Value = Math.Clamp(level, _brightnessBar.Minimum, _brightnessBar.Maximum);
        ApplyLevel();
    }

    private void ShowWindow()
    {
        Show();
        WindowState = FormWindowState.Normal;
        ShowInTaskbar = true;
        Activate();
    }

    private void ShowError(string message)
    {
        if (message == _lastErrorMessage)
            return;

        _lastErrorMessage = message;
        _trayIcon.BalloonTipTitle = "Brightness Controller";
        _trayIcon.BalloonTipText = message;
        _trayIcon.ShowBalloonTip(3500);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        RegisterHotKey(Handle, DimHotkeyId, ModControl | ModAlt, VkDown);
        RegisterHotKey(Handle, BrightenHotkeyId, ModControl | ModAlt, VkUp);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey)
        {
            var id = m.WParam.ToInt32();
            if (id == DimHotkeyId)
                SetLevel(_brightnessBar.Value - 5);
            else if (id == BrightenHotkeyId)
                SetLevel(_brightnessBar.Value + 5);
        }

        base.WndProc(ref m);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Hide();
        ShowInTaskbar = false;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_exiting)
        {
            base.OnFormClosing(e);
            return;
        }

        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            ShowInTaskbar = false;
        }

        base.OnFormClosing(e);
    }

    private void ExitApplication()
    {
        if (_exiting)
            return;

        _exiting = true;
        UnregisterHotKey(Handle, DimHotkeyId);
        UnregisterHotKey(Handle, BrightenHotkeyId);
        RestoreNormal();
        _trayIcon.Visible = false;
        Application.Exit();
    }

    public void RestoreNormal()
    {
        _controller.Restore();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _trayIcon.Dispose();
            _trayMenu.Dispose();
            _controller.Dispose();
        }

        base.Dispose(disposing);
    }
}
