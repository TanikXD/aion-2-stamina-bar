using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Aion2DpsOverlay;

public partial class StaminaWindow : Window
{
    private readonly AppSettings _settings;
    private readonly CombatEngine _engine;
    private readonly TrayManager _tray;
    private readonly DispatcherTimer _timer;

    private SettingsWindow? _settingsWin;
    private double _displayPercent = 100.0;
    private double _trailPercent = 100.0;
    private double _displayRecharge = 1.0;
    private int _prevDodgesLeft = -1;
    private double _prevTarget = 100.0;
    private double _wavePhase;
    private double _floatPhase;
    private double _regenBurst;
    private DateTime? _fullSince = DateTime.Now;

    private bool _isLocked;
    private bool _isClosed;
    private IntPtr _hwnd;
    private readonly int _myPid = Environment.ProcessId;
    private uint _lastFgPid;
    private bool _lastFgIsAion;

    private DateTime _lastCombatEntered = DateTime.MinValue;
    private DateTime _lastCombatExited = DateTime.MinValue;

    public bool ForcePreview { get; set; }

    public StaminaWindow()
    {
        InitializeComponent();
        _settings = AppSettings.Load();
        _engine = new CombatEngine(_settings);
        _engine.Start();

        if (_settings.StaminaLeft.HasValue && _settings.StaminaTop.HasValue)
        {
            Left = _settings.StaminaLeft.Value;
            Top = _settings.StaminaTop.Value;
        }
        else
        {
            var area = SystemParameters.WorkArea;
            Left = area.Width / 2 - 120;
            Top = area.Height / 2 - 30;
        }

        _tray = new TrayManager(
            initialLang: _settings.Language,
            onToggleStamina: ToggleStamina,
            onToggleLock: ToggleClickThrough,
            onOpenSettings: OpenSettings,
            onExit: () => Close());
        SyncTrayState();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _timer.Tick += (_, _) =>
        {
            UpdateOverlayVisibility();
            if (IsVisible) UpdateRing();
        };
        _timer.Start();

        MouseWheel += StaminaWindow_MouseWheel;
        MouseRightButtonUp += StaminaWindow_MouseRightButtonUp;

        _ = CheckUpdatesOnStartupAsync();
    }

    private async Task CheckUpdatesOnStartupAsync()
    {
        if (!_settings.CheckUpdatesOnStartup) return;
        await Task.Delay(2000);
        if (_isClosed) return;

        var info = await UpdateChecker.CheckAsync();
        if (!_isClosed && info != null && info.Version != _settings.SkippedUpdateVersion)
        {
            new UpdateWindow(info, _settings).Show();
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);
        RegisterHotKey(_hwnd, 9001, 0, 0x78); // F9
    }

    protected override void OnClosed(EventArgs e)
    {
        _isClosed = true;
        _settings.StaminaLeft = Left;
        _settings.StaminaTop = Top;
        _settings.Save();

        if (_hwnd != IntPtr.Zero) UnregisterHotKey(_hwnd, 9001);
        _timer.Stop();
        _settingsWin?.Close();
        _tray.Dispose();
        _engine.Dispose();
        base.OnClosed(e);
        Application.Current.Shutdown();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0x0312 && wParam.ToInt32() == 9001)
        {
            ToggleClickThrough();
            handled = true;
        }
        return IntPtr.Zero;
    }

    private void SyncTrayState() => _tray.UpdateStates(_settings.EnableStaminaRing, _isLocked);

    public void ToggleClickThrough()
    {
        _isLocked = !_isLocked;
        ApplyClickThrough();
        SyncTrayState();
    }

    private void ApplyClickThrough()
    {
        if (_hwnd == IntPtr.Zero) return;
        int exStyle = GetWindowLong(_hwnd, -20);
        SetWindowLong(_hwnd, -20, _isLocked ? (exStyle | 0x20 | 0x80000) : (exStyle & ~0x20));
    }

    private void ToggleStamina()
    {
        _settings.EnableStaminaRing = !_settings.EnableStaminaRing;
        _settings.Save();
        SyncTrayState();
        UpdateOverlayVisibility();
    }

    private void OpenSettings()
    {
        if (_settingsWin != null && _settingsWin.IsVisible)
        {
            _settingsWin.Activate();
            return;
        }

        ForcePreview = true;
        _settingsWin = new SettingsWindow(_settings, () =>
        {
            _tray.RefreshLanguage(_settings.Language);
            SyncTrayState();
            UpdateOverlayVisibility();
        });
        _settingsWin.Closed += (_, _) =>
        {
            ForcePreview = false;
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

        bool show = (gameActive || settingsOpen) && _settings.EnableStaminaRing;
        if (show)
        {
            if (!IsVisible) { Show(); ApplyClickThrough(); }
        }
        else if (IsVisible)
        {
            Hide();
        }
    }

    private void StaminaWindow_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_isLocked) return;
        double delta = e.Delta > 0 ? 0.05 : -0.05;
        _settings.RingScale = Math.Clamp(_settings.RingScale + delta, 0.6, 1.6);
        _settings.Save();
    }

    private void StaminaWindow_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isLocked) OpenSettings();
    }

    private void TriggerOutwardWave()
    {
        CombatWave.Stroke = new SolidColorBrush(Color.FromArgb(0xFA, 0xFB, 0x92, 0x3C));
        WaveGlow.Color = Color.FromRgb(0xEA, 0x58, 0x0C);
        WaveGlow.BlurRadius = 22;

        var scaleAnim = new DoubleAnimation(0.95, 1.85, TimeSpan.FromMilliseconds(420))
        {
            EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut }
        };
        var opacityAnim = new DoubleAnimation(0.95, 0.0, TimeSpan.FromMilliseconds(420));
        var thickAnim = new DoubleAnimation(6.0, 1.5, TimeSpan.FromMilliseconds(420));

        WaveScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
        WaveScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
        CombatWave.BeginAnimation(UIElement.OpacityProperty, opacityAnim);
        CombatWave.BeginAnimation(System.Windows.Shapes.Shape.StrokeThicknessProperty, thickAnim);

        _regenBurst = 1.0;
    }

    private void TriggerInwardWave()
    {
        CombatWave.Stroke = new SolidColorBrush(Color.FromArgb(0xFA, 0x4A, 0xDE, 0x80));
        WaveGlow.Color = Color.FromRgb(0x16, 0xA3, 0x4A);
        WaveGlow.BlurRadius = 20;

        var scaleAnim = new DoubleAnimation(1.85, 0.90, TimeSpan.FromMilliseconds(460))
        {
            EasingFunction = new CircleEase { EasingMode = EasingMode.EaseOut }
        };
        var opacityAnim = new DoubleAnimation(0.90, 0.0, TimeSpan.FromMilliseconds(460));
        var thickAnim = new DoubleAnimation(2.0, 6.0, TimeSpan.FromMilliseconds(460));

        WaveScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
        WaveScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
        CombatWave.BeginAnimation(UIElement.OpacityProperty, opacityAnim);
        CombatWave.BeginAnimation(System.Windows.Shapes.Shape.StrokeThicknessProperty, thickAnim);
    }

    private void UpdateRing()
    {
        var snap = _engine.GetStamina();

        if (snap.CombatEnteredAt != _lastCombatEntered)
        {
            _lastCombatEntered = snap.CombatEnteredAt;
            if (_lastCombatEntered != DateTime.MinValue) TriggerOutwardWave();
        }
        if (snap.CombatExitedAt != _lastCombatExited)
        {
            _lastCombatExited = snap.CombatExitedAt;
            if (_lastCombatExited != DateTime.MinValue) TriggerInwardWave();
        }

        if (_settings.UseStraightBar)
        {
            BarWrap.Visibility = Visibility.Visible;
            RingWrap.Visibility = Visibility.Collapsed;
        }
        else
        {
            BarWrap.Visibility = Visibility.Collapsed;
            RingWrap.Visibility = Visibility.Visible;
        }

        double multX = _settings.EnableTransform ? _settings.RingScaleX : 1.0;
        double multY = _settings.EnableTransform ? _settings.RingScaleY : 1.0;

        RootScale.ScaleX = _settings.RingScale * multX;
        RootScale.ScaleY = _settings.RingScale * multY;

        double antiX = 1.0 / Math.Max(0.1, multX);
        double antiY = 1.0 / Math.Max(0.1, multY);

        TextAntiScale.ScaleX = antiX;
        TextAntiScale.ScaleY = antiY;
        BarTextAntiScale.ScaleX = antiX;
        BarTextAntiScale.ScaleY = antiY;
        CalibAntiScale.ScaleX = antiX;
        CalibAntiScale.ScaleY = antiY;
        DodgeAntiScale.ScaleX = antiX;
        DodgeAntiScale.ScaleY = antiY;

        LabelText.Visibility = _settings.ShowPercentText ? Visibility.Visible : Visibility.Collapsed;
        BarLabelText.Visibility = _settings.ShowPercentText ? Visibility.Visible : Visibility.Collapsed;
        CalibBadge.Visibility = (_settings.ShowCalibrationIcon && snap.IsCalibrated) ? Visibility.Visible : Visibility.Collapsed;
        MovingWaves.Visibility = _settings.EnableWaves ? Visibility.Visible : Visibility.Collapsed;
        BarMovingWaves.Visibility = _settings.EnableWaves ? Visibility.Visible : Visibility.Collapsed;

        if (_settings.EnableFloating)
        {
            _floatPhase += 0.03;
            FloatTransform.Y = Math.Round(Math.Sin(_floatPhase) * 2.0);
        }
        else
        {
            FloatTransform.Y = 0;
        }

        double target = snap.Percent;
        if (target - _prevTarget >= 12.0) _regenBurst = 1.0;
        _prevTarget = target;
        _regenBurst = Math.Max(0.0, _regenBurst - 0.04);

        _displayPercent += (target - _displayPercent) * 0.50;
        if (Math.Abs(target - _displayPercent) < 0.25) _displayPercent = target;

        double clamped = Math.Clamp(_displayPercent, 0.0, 100.0);

        if (_trailPercent < clamped) _trailPercent = clamped;
        else _trailPercent += (clamped - _trailPercent) * 0.10;

        if (_settings.EnableWaves)
        {
            bool isRegenerating = target > _displayPercent + 0.5 || _regenBurst > 0.1;
            double waveSpeed = isRegenerating ? (2.2 + _regenBurst * 2.5) : 0.85;
            _wavePhase = (_wavePhase + waveSpeed) % 84.0;
            WaveShift.X = -_wavePhase;
            WaveShift.Y = Math.Sin(_wavePhase / 84.0 * Math.PI * 2.0) * 2.5;
            BarWaveShift.X = -((_wavePhase * 1.5) % 154.0);
        }

        ApplyThemeColors(clamped, snap.IsInCombat);
        OuterGlow.BlurRadius = 10 + _regenBurst * 10 + (clamped < 26 ? 4 : 0);
        BarOuterGlow.BlurRadius = 10 + _regenBurst * 10 + (clamped < 26 ? 4 : 0);

        UpdateArc(ArcPath, ArcSeg, clamped);
        UpdateArc(TrailPath, TrailSeg, (_settings.EnableGhostTrail && _trailPercent > clamped + 1.0) ? _trailPercent : 0.0);
        LabelText.Text = Math.Round(clamped).ToString();

        BarFill.Width = Math.Clamp(clamped * 1.50, 0.0, 150.0);
        BarTrail.Width = (_settings.EnableGhostTrail && _trailPercent > clamped + 1.0)
            ? Math.Clamp(_trailPercent * 1.50, 0.0, 150.0)
            : BarFill.Width;
        BarLabelText.Text = $"{Math.Round(clamped)}%";

        UpdateDodgePanel(snap);

        double maxOp = Math.Clamp(_settings.RingMaxOpacity, 0.2, 1.0);
        double targetOpacity;

        if (ForcePreview || _settings.AlwaysShowStamina)
        {
            targetOpacity = maxOp;
        }
        else if (clamped >= 99.5)
        {
            _fullSince ??= DateTime.Now;
            bool hideNow = _settings.HideWhenFull && (DateTime.Now - _fullSince.Value).TotalSeconds >= _settings.HideDelaySec;
            if (!_isLocked && (RingWrap.IsMouseOver || BarWrap.IsMouseOver))
                targetOpacity = 0.70 * maxOp;
            else
                targetOpacity = hideNow ? 0.0 : (0.45 * maxOp);
        }
        else
        {
            _fullSince = null;
            targetOpacity = maxOp;
        }

        if (_settings.ShowCalibrationIcon && snap.IsCalibrated && targetOpacity < 0.85 * maxOp)
            targetOpacity = 0.85 * maxOp;

        double speed = targetOpacity > RootContent.Opacity ? 0.45 : 0.15;
        RootContent.Opacity += (targetOpacity - RootContent.Opacity) * speed;
        if (targetOpacity == 0.0 && RootContent.Opacity < 0.01) RootContent.Opacity = 0.0;
        RingWrap.Opacity = 1.0;
        BarWrap.Opacity = 1.0;
    }

    private void ApplyThemeColors(double clamped, bool inCombat)
    {
        if (clamped >= 60)
        {
            switch (_settings.ColorTheme)
            {
                case "Cyan":
                    BaseStop1.Color = BarStop1.Color = Color.FromRgb(0x08, 0x91, 0xB2);
                    BaseStop2.Color = BarStop2.Color = Color.FromRgb(0x22, 0xD3, 0xEE);
                    BaseStop3.Color = BarStop3.Color = Color.FromRgb(0x06, 0xB6, 0xD4);
                    OuterGlow.Color = BarOuterGlow.Color = _regenBurst > 0.2 ? Color.FromRgb(0x67, 0xE8, 0xF9) : Color.FromRgb(0x06, 0xB6, 0xD4);
                    break;
                case "Gold":
                    BaseStop1.Color = BarStop1.Color = Color.FromRgb(0xB4, 0x53, 0x09);
                    BaseStop2.Color = BarStop2.Color = Color.FromRgb(0xFD, 0xE0, 0x47);
                    BaseStop3.Color = BarStop3.Color = Color.FromRgb(0xD9, 0x77, 0x06);
                    OuterGlow.Color = BarOuterGlow.Color = Color.FromRgb(0xFA, 0xCC, 0x15);
                    break;
                default:
                    BaseStop1.Color = BarStop1.Color = Color.FromRgb(0x15, 0x80, 0x3D);
                    BaseStop2.Color = BarStop2.Color = Color.FromRgb(0x4A, 0xDE, 0x80);
                    BaseStop3.Color = BarStop3.Color = Color.FromRgb(0x16, 0xA3, 0x4A);
                    OuterGlow.Color = BarOuterGlow.Color = _regenBurst > 0.2 ? Color.FromRgb(0x86, 0xEF, 0xAC) : Color.FromRgb(0x22, 0xC5, 0x5E);
                    break;
            }
        }
        else if (clamped >= 26)
        {
            BaseStop1.Color = BarStop1.Color = Color.FromRgb(0xB4, 0x53, 0x09);
            BaseStop2.Color = BarStop2.Color = Color.FromRgb(0xFB, 0xBF, 0x24);
            BaseStop3.Color = BarStop3.Color = Color.FromRgb(0xF5, 0x9E, 0x0B);
            OuterGlow.Color = BarOuterGlow.Color = Color.FromRgb(0xF5, 0x9E, 0x0B);
        }
        else
        {
            BaseStop1.Color = BarStop1.Color = Color.FromRgb(0x99, 0x1B, 0x1B);
            BaseStop2.Color = BarStop2.Color = Color.FromRgb(0xF8, 0x71, 0x71);
            BaseStop3.Color = BarStop3.Color = Color.FromRgb(0xEF, 0x44, 0x44);
            OuterGlow.Color = BarOuterGlow.Color = Color.FromRgb(0xEF, 0x44, 0x44);
        }
    }

    private void UpdateDodgePanel(StaminaSnapshot snap)
    {
        if (!_settings.ShowDodgeCount && !_settings.ShowDodgeRecharge)
        {
            DodgePanel.Visibility = Visibility.Collapsed;
            return;
        }

        DodgePanel.Visibility = Visibility.Visible;
        CombatBadge.Visibility = snap.IsInCombat ? Visibility.Visible : Visibility.Collapsed;

        DodgeCountText.Visibility = _settings.ShowDodgeCount ? Visibility.Visible : Visibility.Collapsed;
        DodgeCountText.Text = $"×{snap.DodgesLeft}";
        DodgeCountText.Foreground = snap.DodgesLeft switch
        {
            0 => new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71)),
            1 => new SolidColorBrush(Color.FromRgb(0xFD, 0xE0, 0x47)),
            _ => new SolidColorBrush(Color.FromRgb(0x86, 0xEF, 0xAC))
        };

        bool showBar = _settings.ShowDodgeRecharge && snap.DodgesLeft < snap.MaxDodges;
        RechargeBox.Visibility = showBar ? Visibility.Visible : Visibility.Collapsed;
        RechargeBox.Margin = _settings.ShowDodgeCount ? new Thickness(6, 0, 0, 0) : new Thickness(0);

        if (showBar)
        {
            if (snap.DodgesLeft != _prevDodgesLeft)
            {
                _displayRecharge = snap.NextDodgeProgress;
                _prevDodgesLeft = snap.DodgesLeft;
            }
            else
            {
                _displayRecharge += (snap.NextDodgeProgress - _displayRecharge) * 0.45;
            }

            RechargeFill.Width = Math.Clamp(_displayRecharge * 44.0, 0.0, 44.0);
            RechargeFill.Background = snap.DodgesLeft == 0
                ? new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24))
                : new SolidColorBrush(Color.FromRgb(0x4A, 0xDE, 0x80));

            if (_settings.ShowDodgeTimer && snap.IsRegenerating && snap.SecToNextDodge > 0.05)
            {
                RechargeTimerText.Text = $"{snap.SecToNextDodge:F1}{Loc.T(_settings.Language, "Sec")}";
                RechargeTimerText.Visibility = Visibility.Visible;
            }
            else
            {
                RechargeTimerText.Visibility = Visibility.Collapsed;
            }
        }
        else
        {
            _prevDodgesLeft = snap.DodgesLeft;
            _displayRecharge = 1.0;
        }
    }

    private static void UpdateArc(System.Windows.Shapes.Path path, ArcSegment seg, double percent)
    {
        if (percent <= 0.5)
        {
            path.Visibility = Visibility.Collapsed;
            return;
        }

        path.Visibility = Visibility.Visible;
        double sweepDeg = Math.Min(359.99, percent * 3.6);
        double rad = (-90.0 + sweepDeg) * Math.PI / 180.0;
        seg.Point = new Point(42.0 + 28.0 * Math.Cos(rad), 42.0 + 28.0 * Math.Sin(rad));
        seg.IsLargeArc = sweepDeg > 180.0;
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!_isLocked && e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
            _settings.StaminaLeft = Left;
            _settings.StaminaTop = Top;
            _settings.Save();
        }
    }

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
}