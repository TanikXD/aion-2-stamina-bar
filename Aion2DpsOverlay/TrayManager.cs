using System.Runtime.InteropServices;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace Aion2DpsOverlay;

public class TrayManager : IDisposable
{
    private readonly WinForms.NotifyIcon _notifyIcon;
    private readonly WinForms.ToolStripMenuItem _dpsItem;
    private readonly WinForms.ToolStripMenuItem _staminaItem;
    private readonly WinForms.ToolStripMenuItem _lockItem;
    private readonly WinForms.ToolStripMenuItem _settingsItem;
    private readonly WinForms.ToolStripMenuItem _resetItem;
    private readonly WinForms.ToolStripMenuItem _exitItem;
    private readonly Drawing.Icon _icon;
    private readonly IntPtr _hIcon;

    public TrayManager(
        string initialLang,
        Action onToggleDps,
        Action onToggleStamina,
        Action onToggleLock,
        Action onOpenSettings,
        Action onReset,
        Action onExit)
    {
        (_icon, _hIcon) = CreateRingIcon();

        var menu = new WinForms.ContextMenuStrip();

        _dpsItem = new WinForms.ToolStripMenuItem("", null, (_, _) => onToggleDps());
        _staminaItem = new WinForms.ToolStripMenuItem("", null, (_, _) => onToggleStamina());
        _lockItem = new WinForms.ToolStripMenuItem("", null, (_, _) => onToggleLock());
        _settingsItem = new WinForms.ToolStripMenuItem("", null, (_, _) => onOpenSettings());
        _resetItem = new WinForms.ToolStripMenuItem("", null, (_, _) => onReset());
        _exitItem = new WinForms.ToolStripMenuItem("", null, (_, _) => onExit());

        menu.Items.Add(_dpsItem);
        menu.Items.Add(_staminaItem);
        menu.Items.Add(_lockItem);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(_settingsItem);
        menu.Items.Add(_resetItem);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(_exitItem);

        _notifyIcon = new WinForms.NotifyIcon
        {
            Icon = _icon,
            Text = "Aion 2 DPS & Stamina",
            ContextMenuStrip = menu,
            Visible = true
        };

        _notifyIcon.DoubleClick += (_, _) => onToggleDps();
        RefreshLanguage(initialLang);
    }

    public void RefreshLanguage(string lang)
    {
        _dpsItem.Text = Loc.T(lang, "TrayDps");
        _staminaItem.Text = Loc.T(lang, "TrayStamina");
        _lockItem.Text = Loc.T(lang, "TrayLock");
        _settingsItem.Text = Loc.T(lang, "TraySettings");
        _resetItem.Text = Loc.T(lang, "TrayReset");
        _exitItem.Text = Loc.T(lang, "TrayExit");
    }

    public void UpdateStates(bool dpsVisible, bool staminaEnabled, bool isLocked)
    {
        _dpsItem.Checked = dpsVisible;
        _staminaItem.Checked = staminaEnabled;
        _lockItem.Checked = isLocked;
    }

    private static (Drawing.Icon Icon, IntPtr Handle) CreateRingIcon()
    {
        using var bmp = new Drawing.Bitmap(32, 32);
        using (var g = Drawing.Graphics.FromImage(bmp))
        {
            g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(Drawing.Color.Transparent);

            using var bgBrush = new Drawing.SolidBrush(Drawing.Color.FromArgb(220, 16, 19, 26));
            g.FillEllipse(bgBrush, 2, 2, 28, 28);

            using var greenPen = new Drawing.Pen(Drawing.Color.FromArgb(74, 222, 128), 5f);
            g.DrawArc(greenPen, 6, 6, 20, 20, -90, 300);

            using var goldPen = new Drawing.Pen(Drawing.Color.FromArgb(214, 196, 161), 1.5f);
            g.DrawEllipse(goldPen, 2, 2, 28, 28);
        }

        IntPtr hIcon = bmp.GetHicon();
        return (Drawing.Icon.FromHandle(hIcon), hIcon);
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _icon.Dispose();
        if (_hIcon != IntPtr.Zero) DestroyIcon(_hIcon);
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);
}