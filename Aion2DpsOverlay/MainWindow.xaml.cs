using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Aion2DpsOverlay;

public partial class MainWindow : Window
{
    private readonly AppSettings _settings;
    private readonly CombatEngine _engine;
    private readonly StaminaWindow _staminaWin;
    private readonly TrayManager _tray;
    private readonly DispatcherTimer _timer;
    private readonly HashSet<uint> _expandedActors = new();

    private SettingsWindow? _settingsWin;
    private bool _isLocked;
    private bool _isCollapsed;
    private bool _dpsHiddenByUser;
    private IntPtr _hwnd;

    private readonly int _myPid = Environment.ProcessId;
    private uint _lastFgPid;
    private bool _lastFgIsAion;

    private static readonly SolidColorBrush[] Palette =
    [
        new(Color.FromRgb(217, 119, 6)),
        new(Color.FromRgb(37, 99, 235)),
        new(Color.FromRgb(124, 58, 237)),
        new(Color.FromRgb(5, 150, 105)),
        new(Color.FromRgb(71, 85, 105))
    ];

    public MainWindow()
    {
        InitializeComponent();
        _settings = AppSettings.Load();
        _engine = new CombatEngine(_settings);

        if (_settings.DpsLeft.HasValue && _settings.DpsTop.HasValue)
        {
            Left = _settings.DpsLeft.Value;
            Top = _settings.DpsTop.Value;
        }

        _engine.Start();

        _staminaWin = new StaminaWindow(_engine, _settings);
        if (_settings.EnableStaminaRing) _staminaWin.Show();

        _tray = new TrayManager(
            initialLang: _settings.Language,
            onToggleDps: ToggleDpsHidden,
            onToggleStamina: ToggleStamina,
            onToggleLock: ToggleClickThrough,
            onOpenSettings: OpenSettings,
            onReset: () => _engine.ResetCombat(),
            onExit: () => Close());
        SyncTrayState();
        ApplyLanguage();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        _timer.Tick += (_, _) =>
        {
            UpdateOverlayVisibility();
            if (IsVisible) RefreshUi();
        };
        _timer.Start();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);
        RegisterHotKey(_hwnd, 9001, 0, 0x78); // F9
        RegisterHotKey(_hwnd, 9002, 0, 0x77); // F8
    }

    protected override void OnClosed(EventArgs e)
    {
        _settings.DpsLeft = Left;
        _settings.DpsTop = Top;
        _settings.StaminaLeft = _staminaWin.Left;
        _settings.StaminaTop = _staminaWin.Top;
        _settings.Save();

        if (_hwnd != IntPtr.Zero)
        {
            UnregisterHotKey(_hwnd, 9001);
            UnregisterHotKey(_hwnd, 9002);
        }
        _timer.Stop();
        _settingsWin?.Close();
        _tray.Dispose();
        _staminaWin.Close();
        _engine.Dispose();
        base.OnClosed(e);
        Application.Current.Shutdown();
    }

    private void SyncTrayState() => _tray.UpdateStates(!_dpsHiddenByUser, _settings.EnableStaminaRing, _isLocked);

    private void ApplyLanguage()
    {
        _tray.RefreshLanguage(_settings.Language);
        StartStopBtn.Content = Loc.T(_settings.Language, _engine.IsDpsRunning ? "Stop" : "Start");
        RefreshUi();
    }

    private void OpenSettings()
    {
        if (_settingsWin != null && _settingsWin.IsVisible)
        {
            _settingsWin.Activate();
            return;
        }

        _staminaWin.ForcePreview = true;
        _settingsWin = new SettingsWindow(_settings, () =>
        {
            ApplyLanguage();
            _staminaWin.ApplyPosition();
            SyncTrayState();
            UpdateOverlayVisibility();
        });
        _settingsWin.Closed += (_, _) =>
        {
            _staminaWin.ForcePreview = false;
            _settingsWin = null;
            UpdateOverlayVisibility();
        };
        _settingsWin.Show();
        UpdateOverlayVisibility();
    }

    private void UpdateOverlayVisibility()
    {
        bool settingsOpen = _settingsWin != null && _settingsWin.IsVisible;
        bool gameActive = true;

        if (!settingsOpen && _settings.HideOutsideGame && _engine.IsGameProcessRunning)
        {
            IntPtr fg = GetForegroundWindow();
            GetWindowThreadProcessId(fg, out uint fgPid);

            if (fgPid == (uint)_myPid)
            {
                gameActive = true;
            }
            else
            {
                if (fgPid != _lastFgPid)
                {
                    _lastFgPid = fgPid;
                    _lastFgIsAion = false;
                    if (fgPid != 0)
                    {
                        try
                        {
                            using var proc = Process.GetProcessById((int)fgPid);
                            _lastFgIsAion = proc.ProcessName.Contains("AION", StringComparison.OrdinalIgnoreCase);
                        }
                        catch { }
                    }
                }
                gameActive = _lastFgIsAion;
            }
        }

        bool showDps = gameActive && !_dpsHiddenByUser;
        bool showStamina = (gameActive || settingsOpen) && _settings.EnableStaminaRing;

        if (showDps)
        {
            if (!IsVisible) { Show(); ApplyClickThrough(); }
        }
        else if (IsVisible) Hide();

        if (showStamina)
        {
            if (!_staminaWin.IsVisible) { _staminaWin.Show(); _staminaWin.SetClickThrough(_isLocked); }
        }
        else if (_staminaWin.IsVisible) _staminaWin.Hide();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0x0312)
        {
            int id = wParam.ToInt32();
            if (id == 9001) { ToggleClickThrough(); handled = true; }
            else if (id == 9002) { ToggleDpsHidden(); handled = true; }
        }
        return IntPtr.Zero;
    }

    private void ApplyClickThrough()
    {
        if (_hwnd == IntPtr.Zero) return;
        int exStyle = GetWindowLong(_hwnd, -20);
        SetWindowLong(_hwnd, -20, _isLocked ? (exStyle | 0x20 | 0x80000) : (exStyle & ~0x20));
    }

    private void ToggleClickThrough()
    {
        _isLocked = !_isLocked;
        ApplyClickThrough();
        LockBtn.Content = _isLocked ? "🔒 F9" : "🔓 F9";
        _staminaWin.SetClickThrough(_isLocked);
        SyncTrayState();
    }

    private void ToggleDpsHidden()
    {
        _dpsHiddenByUser = !_dpsHiddenByUser;
        SyncTrayState();
        UpdateOverlayVisibility();
    }

    private void ToggleStamina()
    {
        _settings.EnableStaminaRing = !_settings.EnableStaminaRing;
        _settings.Save();
        SyncTrayState();
        UpdateOverlayVisibility();
    }

    private void RefreshUi()
    {
        var snap = _engine.GetSnapshot();
        string l = _settings.Language;
        string stateWord = snap.IsDpsRunning ? snap.Status : Loc.T(l, "StateStop");
        string secUnit = Loc.T(l, "Sec");
        string perSec = Loc.T(l, "PerSec");

        StatusDot.Fill = snap.IsDpsRunning
            ? new SolidColorBrush(Color.FromRgb(0x22, 0xC5, 0x5E))
            : new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8));

        StatusText.Text = snap.DurationSec > 0 ? $" • {snap.DurationSec:F1}{secUnit} | {stateWord}" : $" • {stateWord}";

        if (_isCollapsed) return;

        if (snap.Actors.Count == 0)
        {
            ActorsList.ItemsSource = null;
            EmptyHint.Text = Loc.T(l, snap.IsDpsRunning ? "HintWaiting" : "HintStopped");
            EmptyHint.Visibility = Visibility.Visible;
            return;
        }

        EmptyHint.Visibility = Visibility.Collapsed;
        ulong maxDmg = snap.Actors[0].TotalDamage;
        ulong grandTotal = 0;
        foreach (var a in snap.Actors) grandTotal += a.TotalDamage;

        var rows = new List<ActorRowVm>(snap.Actors.Count);
        for (int i = 0; i < snap.Actors.Count; i++)
        {
            var a = snap.Actors[i];
            double width = maxDmg > 0 ? Math.Max(4, 446.0 * a.TotalDamage / maxDmg) : 4;
            double pct = grandTotal > 0 ? a.TotalDamage * 100.0 / grandTotal : 0;
            bool expanded = _expandedActors.Contains(a.Id);

            var skillRows = new List<SkillRowVm>();
            if (expanded && a.Skills.Count > 0)
            {
                ulong maxSkill = a.Skills[0].Damage;
                foreach (var s in a.Skills)
                {
                    double sw = maxSkill > 0 ? Math.Max(4, 430.0 * s.Damage / maxSkill) : 4;
                    skillRows.Add(new SkillRowVm(s.Name, FormatNum(s.Damage), $"{s.Percent:F1}%", sw));
                }
            }

            rows.Add(new ActorRowVm(
                a.Id, i + 1, a.Name, FormatNum(a.TotalDamage), $"{FormatNum((ulong)a.Dps)}{perSec}", $"{pct:F1}%",
                width, Palette[Math.Min(i, Palette.Length - 1)],
                expanded ? Visibility.Visible : Visibility.Collapsed, skillRows));
        }

        ActorsList.ItemsSource = rows;
    }

    private static string FormatNum(ulong val) => val switch
    {
        >= 1_000_000 => $"{val / 1_000_000.0:F2}M",
        >= 1_000 => $"{val / 1_000.0:F1}K",
        _ => val.ToString()
    };

    private void StartStop_Click(object sender, RoutedEventArgs e)
    {
        if (_engine.IsDpsRunning)
        {
            _engine.StopDps();
            StartStopBtn.Content = Loc.T(_settings.Language, "Start");
            StartStopBtn.Background = new SolidColorBrush(Color.FromArgb(0x35, 0x22, 0xC5, 0x5E));
            StartStopBtn.Foreground = new SolidColorBrush(Color.FromRgb(0x86, 0xEF, 0xAC));
        }
        else
        {
            _engine.StartDps();
            StartStopBtn.Content = Loc.T(_settings.Language, "Stop");
            StartStopBtn.Background = new SolidColorBrush(Color.FromArgb(0x40, 0xEF, 0x44, 0x44));
            StartStopBtn.Foreground = new SolidColorBrush(Color.FromRgb(0xFC, 0xA5, 0xA5));
        }
        RefreshUi();
    }

    private void Collapse_Click(object sender, RoutedEventArgs e)
    {
        _isCollapsed = !_isCollapsed;
        BodyPanel.Visibility = _isCollapsed ? Visibility.Collapsed : Visibility.Visible;
        HeaderGrid.Margin = _isCollapsed ? new Thickness(0) : new Thickness(0, 0, 0, 6);
        CollapseBtn.Content = _isCollapsed ? "▢" : "—";
        if (!_isCollapsed) RefreshUi();
    }

    private void Settings_Click(object sender, RoutedEventArgs e) => OpenSettings();
    private void HideDps_Click(object sender, RoutedEventArgs e) => ToggleDpsHidden();
    private void StaminaToggle_Click(object sender, RoutedEventArgs e) => ToggleStamina();
    private void Lock_Click(object sender, RoutedEventArgs e) => ToggleClickThrough();
    private void Reset_Click(object sender, RoutedEventArgs e) => _engine.ResetCombat();
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!_isLocked && e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void ActorRow_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is uint id)
        {
            if (!_expandedActors.Add(id)) _expandedActors.Remove(id);
            RefreshUi();
        }
    }

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
}

public record SkillRowVm(string Name, string DamageText, string PercentText, double BarWidth);
public record ActorRowVm(
    uint Id, int Rank, string Name, string DamageText, string DpsText, string PercentText,
    double BarWidth, SolidColorBrush BarBrush, Visibility SkillsVisibility, List<SkillRowVm> Skills);