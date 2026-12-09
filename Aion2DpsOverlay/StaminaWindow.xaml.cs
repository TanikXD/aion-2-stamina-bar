using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Aion2DpsOverlay;

public partial class StaminaWindow : Window
{
    private readonly CombatEngine _engine;
    private readonly AppSettings _settings;
    private readonly DispatcherTimer _timer;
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
    private IntPtr _hwnd;
    private IntPtr _gameHwnd;
    private DateTime _lastHwndCheck = DateTime.MinValue;

    public bool ForcePreview { get; set; }

    public StaminaWindow(CombatEngine engine, AppSettings settings)
    {
        InitializeComponent();
        _engine = engine;
        _settings = settings;

        ApplyPosition();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _timer.Tick += (_, _) => UpdateRing();
        _timer.Start();

        MouseWheel += StaminaWindow_MouseWheel;
    }

    private void StaminaWindow_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_isLocked) return;
        double delta = e.Delta > 0 ? 0.05 : -0.05;
        _settings.RingScale = Math.Clamp(_settings.RingScale + delta, 0.6, 1.6);
        _settings.Save();
    }

    public void ApplyPosition()
    {
        if (_settings.AnchorToCharacter)
        {
            var center = GetGameCenter();
            Left = center.X + _settings.AnchorOffsetX - (Width / 2);
            Top = center.Y + _settings.AnchorOffsetY - (Height / 2);
        }
    }

    private Point GetGameCenter()
    {
        var now = DateTime.Now;
        if ((now - _lastHwndCheck).TotalSeconds > 2.0 || _gameHwnd == IntPtr.Zero)
        {
            _lastHwndCheck = now;
            var proc = Process.GetProcesses().FirstOrDefault(p => p.ProcessName.Contains("AION", StringComparison.OrdinalIgnoreCase));
            _gameHwnd = proc?.MainWindowHandle ?? IntPtr.Zero;
        }

        if (_gameHwnd != IntPtr.Zero && GetWindowRect(_gameHwnd, out RECT r) && (r.Right - r.Left) > 300)
        {
            return new Point((r.Left + r.Right) / 2.0, (r.Top + r.Bottom) / 2.0);
        }

        return new Point(SystemParameters.PrimaryScreenWidth / 2.0, SystemParameters.PrimaryScreenHeight / 2.0);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
    }

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        base.OnClosed(e);
    }

    public void SetClickThrough(bool locked)
    {
        _isLocked = locked;
        if (_hwnd == IntPtr.Zero) return;
        int exStyle = GetWindowLong(_hwnd, -20);
        SetWindowLong(_hwnd, -20, locked ? (exStyle | 0x20 | 0x80000) : (exStyle & ~0x20));
    }

    private void UpdateRing()
    {
        var snap = _engine.GetStamina();

        RootScale.ScaleX = _settings.RingScale;
        RootScale.ScaleY = _settings.RingScale;
        LabelText.Visibility = _settings.ShowPercentText ? Visibility.Visible : Visibility.Collapsed;
        CalibBadge.Visibility = (_settings.ShowCalibrationIcon && snap.IsCalibrated) ? Visibility.Visible : Visibility.Collapsed;
        MovingWaves.Visibility = _settings.EnableWaves ? Visibility.Visible : Visibility.Collapsed;

        // Плавное парение эфира
        if (_settings.EnableFloating)
        {
            _floatPhase += 0.04;
            RootContent.Margin = new Thickness(0, Math.Sin(_floatPhase) * 2.5, 0, 0);
        }
        else
        {
            RootContent.Margin = new Thickness(0);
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
        }

        ApplyThemeColors(clamped, snap.IsInCombat);
        OuterGlow.BlurRadius = 10 + _regenBurst * 10 + (clamped < 26 ? 4 : 0);

        UpdateArc(ArcPath, ArcSeg, clamped);
        UpdateArc(TrailPath, TrailSeg, (_settings.EnableGhostTrail && _trailPercent > clamped + 1.0) ? _trailPercent : 0.0);

        LabelText.Text = Math.Round(clamped).ToString();

        UpdateDodgePanel(snap);

        double maxOp = Math.Clamp(_settings.RingMaxOpacity, 0.2, 1.0);
        double targetOpacity;

        if (ForcePreview)
        {
            targetOpacity = maxOp;
        }
        else if (clamped >= 99.5)
        {
            _fullSince ??= DateTime.Now;
            bool hideNow = _settings.HideWhenFull && (DateTime.Now - _fullSince.Value).TotalSeconds >= _settings.HideDelaySec;
            if (!_isLocked && RingWrap.IsMouseOver)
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
    }

    private void ApplyThemeColors(double clamped, bool inCombat)
    {
        if (clamped >= 60)
        {
            switch (_settings.ColorTheme)
            {
                case "Cyan":
                    BaseStop1.Color = Color.FromRgb(0x08, 0x91, 0xB2);
                    BaseStop2.Color = Color.FromRgb(0x22, 0xD3, 0xEE);
                    BaseStop3.Color = Color.FromRgb(0x06, 0xB6, 0xD4);
                    OuterGlow.Color = _regenBurst > 0.2 ? Color.FromRgb(0x67, 0xE8, 0xF9) : Color.FromRgb(0x06, 0xB6, 0xD4);
                    break;
                case "Gold":
                    BaseStop1.Color = Color.FromRgb(0xB4, 0x53, 0x09);
                    BaseStop2.Color = Color.FromRgb(0xFD, 0xE0, 0x47);
                    BaseStop3.Color = Color.FromRgb(0xD9, 0x77, 0x06);
                    OuterGlow.Color = Color.FromRgb(0xFA, 0xCC, 0x15);
                    break;
                default: // Green
                    BaseStop1.Color = Color.FromRgb(0x15, 0x80, 0x3D);
                    BaseStop2.Color = Color.FromRgb(0x4A, 0xDE, 0x80);
                    BaseStop3.Color = Color.FromRgb(0x16, 0xA3, 0x4A);
                    OuterGlow.Color = _regenBurst > 0.2 ? Color.FromRgb(0x86, 0xEF, 0xAC) : Color.FromRgb(0x22, 0xC5, 0x5E);
                    break;
            }
        }
        else if (clamped >= 26)
        {
            BaseStop1.Color = Color.FromRgb(0xB4, 0x53, 0x09);
            BaseStop2.Color = Color.FromRgb(0xFB, 0xBF, 0x24);
            BaseStop3.Color = Color.FromRgb(0xF5, 0x9E, 0x0B);
            OuterGlow.Color = Color.FromRgb(0xF5, 0x9E, 0x0B);
        }
        else
        {
            BaseStop1.Color = Color.FromRgb(0x99, 0x1B, 0x1B);
            BaseStop2.Color = Color.FromRgb(0xF8, 0x71, 0x71);
            BaseStop3.Color = Color.FromRgb(0xEF, 0x44, 0x44);
            OuterGlow.Color = Color.FromRgb(0xEF, 0x44, 0x44);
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
            if (_settings.AnchorToCharacter)
            {
                var center = GetGameCenter();
                _settings.AnchorOffsetX = (Left + Width / 2.0) - center.X;
                _settings.AnchorOffsetY = (Top + Height / 2.0) - center.Y;
                _settings.AnchorPreset = "Custom";
                _settings.Save();
            }
        }
    }

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }
}