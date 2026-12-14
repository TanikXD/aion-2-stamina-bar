using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Aion2DpsOverlay;

public partial class StaminaWindow : Window
{
    private readonly AppSettings _settings;
    private readonly CombatEngine _engine;
    private readonly TrayManager _tray;
    private readonly NumbersWindow _numbersWin;
    private readonly DispatcherTimer _timer;
    private readonly Random _rng = new();

    private SettingsWindow? _settingsWin;
    private double _displayPercent = 100.0;
    private double _trailPercent = 100.0;
    private double _displayRecharge = 1.0;
    private int _prevDodgesLeft = -1;
    private double _prevTarget = 100.0;
    private double _wavePhase;
    private double _airPhase;
    private double _windPhase;
    private double _shimmerPos = -40.0;
    private double _floatPhase;
    private double _pulsePhase;
    private double _regenBurst;
    private DateTime? _fullSince = DateTime.Now;
    private DateTime _lastBoltUpdate = DateTime.MinValue;
    private DateTime _lastFrameTime = DateTime.Now;

    private bool _isLocked;
    private bool _isClosed;
    private IntPtr _hwnd;
    private readonly int _myPid = Environment.ProcessId;
    private uint _lastFgPid;
    private bool _lastFgIsAion;

    private DateTime _lastCombatEntered = DateTime.MinValue;
    private DateTime _lastCombatExited = DateTime.MinValue;

    private string _lastGeomKey = "";
    private string _lastTickKey = "";
    private string _lastSegmentKey = "";
    private string _lastParticleMode = "";

    private record SegmentItem(
        double StartFrac, double EndFrac, double StartDeg, double EndDeg,
        Path? FillPath, ArcSegment? FillSeg, Border? BarFill, double BarMaxW);
    private readonly List<SegmentItem> _segments = new();

    private class Particle { public Ellipse Shape = null!; public double X, Y, Vx, Vy, Size, Phase; }
    private readonly List<Particle> _ringParticles = new();
    private readonly List<Particle> _barParticles = new();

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
            Left = area.Width / 2 - 220;
            Top = area.Height / 2 - 120;
        }

        _numbersWin = new NumbersWindow(_settings, OpenSettings);

        _tray = new TrayManager(
            initialLang: _settings.Language,
            onToggleStamina: ToggleStamina,
            onToggleLock: ToggleClickThrough,
            onOpenSettings: OpenSettings,
            onExit: () => Close());
        SyncTrayState();

        _lastFrameTime = DateTime.Now;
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
        RegisterHotKey(_hwnd, 9001, 0, 0x78);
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
        _numbersWin.Close();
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
        _numbersWin.SetClickThrough(_isLocked);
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

        bool showMain = (gameActive || settingsOpen) && _settings.EnableStaminaRing;
        if (showMain)
        {
            if (!IsVisible) { Show(); ApplyClickThrough(); }
        }
        else if (IsVisible)
        {
            Hide();
        }

        bool showNumbers = showMain && _settings.SeparateNumbers && _settings.ShowPercentText;
        if (showNumbers)
        {
            if (!_numbersWin.IsVisible) { _numbersWin.Show(); _numbersWin.SetClickThrough(_isLocked); }
        }
        else if (_numbersWin.IsVisible)
        {
            _numbersWin.Hide();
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
        CombatWave.BeginAnimation(Shape.StrokeThicknessProperty, thickAnim);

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
        CombatWave.BeginAnimation(Shape.StrokeThicknessProperty, thickAnim);
    }

    private void UpdateRing()
    {
        var snap = _engine.GetStamina();
        var now = DateTime.Now;
        double dt = Math.Clamp((now - _lastFrameTime).TotalSeconds, 0.001, 0.1);
        _lastFrameTime = now;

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

        string style = _settings.GaugeStyle;
        bool isBar = style == "Bar";
        bool isArc = style == "ArcGauge";
        bool segmented = _settings.SegmentByDodges;

        double mx = _settings.RingScale * (_settings.EnableTransform ? _settings.RingScaleX : 1.0);
        double my = _settings.RingScale * (_settings.EnableTransform ? _settings.RingScaleY : 1.0);

        double ringW = Math.Round(84.0 * mx);
        double ringH = Math.Round(84.0 * my);
        double cx = ringW / 2.0, cy = ringH / 2.0;
        double rx = 28.0 * mx, ry = 28.0 * my;
        double strokeW = Math.Round(10.5 * Math.Clamp(Math.Min(mx, my), 0.55, 2.2), 1);

        double barW = Math.Round(154.0 * mx);
        double barH = Math.Round(22.0 * my);
        double barInnerW = Math.Max(10.0, barW - 2.0);
        double barInnerH = Math.Max(6.0, barH - 2.0);

        EnsureVectorLayout(style, segmented, ringW, ringH, cx, cy, rx, ry, strokeW, barW, barH, barInnerW, barInnerH);

        BarWrap.Visibility = isBar ? Visibility.Visible : Visibility.Collapsed;
        RingWrap.Visibility = isBar ? Visibility.Collapsed : Visibility.Visible;

        bool inlineNumbers = _settings.ShowPercentText && !_settings.SeparateNumbers;
        LabelText.Visibility = inlineNumbers ? Visibility.Visible : Visibility.Collapsed;
        BarLabelText.Visibility = inlineNumbers ? Visibility.Visible : Visibility.Collapsed;
        CalibBadge.Visibility = (_settings.ShowCalibrationIcon && snap.IsCalibrated) ? Visibility.Visible : Visibility.Collapsed;

        LabelText.FontSize = Math.Round(13.5 * _settings.RingScale, 1);
        BarLabelText.FontSize = Math.Round(11.0 * Math.Clamp(_settings.RingScale, 0.75, 1.5), 1);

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

        // ПЛАВНАЯ ИНТЕРПОЛЯЦИЯ БЕЗ ДЁРГАНИЯ: дельта-тайминг dt вместо скачков
        double lerpSpeed = Math.Abs(target - _displayPercent) > 20 ? 28.0 : 18.0;
        double factor = 1.0 - Math.Exp(-lerpSpeed * dt);
        _displayPercent += (target - _displayPercent) * factor;
        if (Math.Abs(target - _displayPercent) < 0.05) _displayPercent = target;

        double clamped = Math.Clamp(_displayPercent, 0.0, 100.0);

        if (_trailPercent < clamped) _trailPercent = clamped;
        else _trailPercent += (clamped - _trailPercent) * (1.0 - Math.Exp(-5.0 * dt));

        bool isRegenerating = target > _displayPercent + 0.5 || _regenBurst > 0.1;

        UpdateInteriorEffects(snap, isRegenerating);
        ApplyThemeColors(clamped);
        ApplyCenterTheme(OuterGlow.Color);

        if (!_settings.EnableGlow)
        {
            OuterGlow.Opacity = 0;
            BarOuterGlow.Opacity = 0;
        }
        else if (clamped < 26 && _settings.EnableLowPulse)
        {
            _pulsePhase += 0.16;
            double pulse = 0.5 + 0.5 * Math.Sin(_pulsePhase);
            OuterGlow.Opacity = BarOuterGlow.Opacity = 0.45 + pulse * 0.55;
            OuterGlow.BlurRadius = BarOuterGlow.BlurRadius = 10 + pulse * 12;
        }
        else
        {
            OuterGlow.Opacity = BarOuterGlow.Opacity = 0.65 + _regenBurst * 0.3;
            OuterGlow.BlurRadius = BarOuterGlow.BlurRadius = 10 + _regenBurst * 10;
        }

        double startDeg = isArc ? 140.0 : -90.0;
        double maxSweep = isArc ? 260.0 : 359.99;

        EnsureDialTicks(style, cx, cy, rx, ry, strokeW);
        EnsureDodgeSegments(style, snap, cx, cy, rx, ry, strokeW, barW, barH);

        if (segmented)
        {
            ArcPath.Visibility = Visibility.Collapsed;
            TrailPath.Visibility = Visibility.Collapsed;
            GaugeTip.Visibility = Visibility.Collapsed;

            SegmentTrackCanvas.Visibility = isBar ? Visibility.Collapsed : Visibility.Visible;
            SegmentFillCanvas.Visibility = isBar ? Visibility.Collapsed : Visibility.Visible;

            double fracNow = clamped / 100.0;
            foreach (var seg in _segments)
            {
                double segLen = seg.EndFrac - seg.StartFrac;
                double localFill = segLen > 0.001 ? Math.Clamp((fracNow - seg.StartFrac) / segLen, 0.0, 1.0) : 0.0;

                if (isBar)
                {
                    if (seg.BarFill != null)
                    {
                        seg.BarFill.Width = localFill >= 0.999 ? seg.BarMaxW : Math.Clamp(localFill * seg.BarMaxW, 0.0, seg.BarMaxW);
                        seg.BarFill.Visibility = localFill > 0.01 ? Visibility.Visible : Visibility.Collapsed;
                    }
                }
                else
                {
                    if (seg.FillPath != null && seg.FillSeg != null)
                    {
                        if (localFill <= 0.01)
                        {
                            seg.FillPath.Visibility = Visibility.Collapsed;
                        }
                        else
                        {
                            seg.FillPath.Visibility = Visibility.Visible;
                            double curDeg = seg.StartDeg + localFill * (seg.EndDeg - seg.StartDeg);
                            double rad = curDeg * Math.PI / 180.0;
                            seg.FillSeg.Point = new Point(cx + rx * Math.Cos(rad), cy + ry * Math.Sin(rad));
                            seg.FillSeg.IsLargeArc = (curDeg - seg.StartDeg) > 180.0;
                        }
                    }
                }
            }
        }
        else
        {
            SegmentTrackCanvas.Visibility = Visibility.Collapsed;
            SegmentFillCanvas.Visibility = Visibility.Collapsed;

            UpdateArc(ArcPath, ArcSeg, clamped, startDeg, maxSweep, cx, cy, rx, ry, out Point tipPt);
            UpdateArc(TrailPath, TrailSeg, (_settings.EnableGhostTrail && _trailPercent > clamped + 1.0) ? _trailPercent : 0.0, startDeg, maxSweep, cx, cy, rx, ry, out _);

            if (!isBar && _settings.ShowGaugeTip && clamped > 1.0 && (isArc || clamped < 99.5))
            {
                GaugeTip.Visibility = Visibility.Visible;
                TipGlow.Color = OuterGlow.Color;
                Canvas.SetLeft(GaugeTip, tipPt.X - 3.75);
                Canvas.SetTop(GaugeTip, tipPt.Y - 3.75);
            }
            else
            {
                GaugeTip.Visibility = Visibility.Collapsed;
            }

            BarFill.Width = clamped >= 99.9 ? barInnerW : Math.Clamp((clamped / 100.0) * barInnerW, 0.0, barInnerW);
            BarTrail.Width = (_settings.EnableGhostTrail && _trailPercent > clamped + 1.0)
                ? Math.Clamp((_trailPercent / 100.0) * barInnerW, 0.0, barInnerW)
                : BarFill.Width;
        }

        LabelText.Text = Math.Round(clamped).ToString();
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

        if (_numbersWin.IsVisible)
            _numbersWin.UpdateDisplay(clamped, RootContent.Opacity, OuterGlow.Color, _settings.EnableGlow);
    }

    private void ApplyCenterTheme(Color accent)
    {
        string cTheme = _settings.CenterTheme;
        CenterDefault.Visibility = cTheme == "Default" ? Visibility.Visible : Visibility.Collapsed;
        CenterAbyss.Visibility = cTheme == "Abyss" ? Visibility.Visible : Visibility.Collapsed;
        CenterDaeva.Visibility = cTheme == "Daeva" ? Visibility.Visible : Visibility.Collapsed;
        CenterCore.Visibility = cTheme == "Core" ? Visibility.Visible : Visibility.Collapsed;

        if (cTheme == "Core")
        {
            CoreStopInner.Color = Color.FromArgb(0x66, accent.R, accent.G, accent.B);
        }
    }

    private void EnsureVectorLayout(
        string style, bool segmented,
        double ringW, double ringH, double cx, double cy, double rx, double ry, double strokeW,
        double barW, double barH, double barInnerW, double barInnerH)
    {
        bool isBar = style == "Bar";
        bool isArc = style == "ArcGauge";

        string gKey = $"{style}_{segmented}_{ringW:F1}_{ringH:F1}_{strokeW:F1}_{barW:F1}_{barH:F1}";
        if (gKey == _lastGeomKey) return;
        _lastGeomKey = gKey;

        if (!isBar)
        {
            RingWrap.Width = ringW;
            RingWrap.Height = ringH;
            TickCanvas.Width = SegmentTrackCanvas.Width = SegmentFillCanvas.Width = TipCanvas.Width = ringW;
            TickCanvas.Height = SegmentTrackCanvas.Height = SegmentFillCanvas.Height = TipCanvas.Height = ringH;
            ArcPath.Width = TrailPath.Width = ArcTrack.Width = ArcRimOuter.Width = ArcRimInner.Width = ringW;
            ArcPath.Height = TrailPath.Height = ArcTrack.Height = ArcRimOuter.Height = ArcRimInner.Height = ringH;

            ArcPath.StrokeThickness = TrailPath.StrokeThickness = strokeW;
            ArcTrack.StrokeThickness = FullTrack.StrokeThickness = strokeW + 0.5;
            CombatWave.Width = Math.Max(20, rx * 2 + strokeW * 1.4);
            CombatWave.Height = Math.Max(20, ry * 2 + strokeW * 1.4);

            RingBrush.Viewport = new Rect(0, 0, ringW, ringH);

            bool showFull = !isArc && !segmented;
            bool showArc = isArc && !segmented;
            FullTrack.Visibility = CenterThemeGrid.Visibility = FullRimOuter.Visibility = FullRimInner.Visibility =
                showFull ? Visibility.Visible : Visibility.Collapsed;
            ArcTrack.Visibility = ArcRimOuter.Visibility = ArcRimInner.Visibility =
                showArc ? Visibility.Visible : Visibility.Collapsed;

            if (!isArc)
            {
                FullTrack.Width = rx * 2 + strokeW + 0.5; FullTrack.Height = ry * 2 + strokeW + 0.5;
                double holeW = Math.Max(4, rx * 2 - strokeW);
                double holeH = Math.Max(4, ry * 2 - strokeW);
                CenterThemeGrid.Width = holeW; CenterThemeGrid.Height = holeH;
                CenterDefault.Width = CenterAbyss.Width = CenterCore.Width = holeW;
                CenterDefault.Height = CenterAbyss.Height = CenterCore.Height = holeH;
                CenterDaeva.Width = holeW; CenterDaeva.Height = holeH;

                FullRimOuter.Width = rx * 2 + strokeW + 3; FullRimOuter.Height = ry * 2 + strokeW + 3;
                FullRimInner.Width = Math.Max(4, rx * 2 - strokeW + 1); FullRimInner.Height = Math.Max(4, ry * 2 - strokeW + 1);

                Point topPt = new(cx, cy - ry);
                ArcFigure.StartPoint = topPt;
                TrailFigure.StartPoint = topPt;
                ArcSeg.Size = new Size(rx, ry);
                TrailSeg.Size = new Size(rx, ry);
            }
            else
            {
                double rad140 = 140.0 * Math.PI / 180.0;
                double rad40 = 40.0 * Math.PI / 180.0;
                double c140 = Math.Cos(rad140), s140 = Math.Sin(rad140);
                double c40 = Math.Cos(rad40), s40 = Math.Sin(rad40);

                Point arcStart = new(cx + rx * c140, cy + ry * s140);
                Point arcEnd = new(cx + rx * c40, cy + ry * s40);
                ArcFigure.StartPoint = TrailFigure.StartPoint = arcStart;
                ArcSeg.Size = TrailSeg.Size = new Size(rx, ry);

                ArcTrackFig.StartPoint = arcStart;
                ArcTrackSeg.Size = new Size(rx, ry);
                ArcTrackSeg.Point = arcEnd;

                double rox = rx + strokeW * 0.55, roy = ry + strokeW * 0.55;
                ArcRimOutFig.StartPoint = new Point(cx + rox * c140, cy + roy * s140);
                ArcRimOutSeg.Size = new Size(rox, roy);
                ArcRimOutSeg.Point = new Point(cx + rox * c40, cy + roy * s40);

                double rix = Math.Max(2, rx - strokeW * 0.55), riy = Math.Max(2, ry - strokeW * 0.55);
                ArcRimInFig.StartPoint = new Point(cx + rix * c140, cy + riy * s140);
                ArcRimInSeg.Size = new Size(rix, riy);
                ArcRimInSeg.Point = new Point(cx + rix * c40, cy + riy * s40);
            }

            DodgePanel.Margin = isArc ? new Thickness(0, -4, 0, 0) : new Thickness(0, 4, 0, 0);
        }
        else
        {
            BarWrap.Width = barW;
            BarWrap.Height = barH;
            BarSegmentCanvas.Width = barW;
            BarSegmentCanvas.Height = barH;
            BarFill.Height = barInnerH;
            BarTrail.Height = barInnerH;
            BarBrush.Viewport = new Rect(0, 0, barInnerW, barInnerH);
            BarOuterBorder.Visibility = segmented ? Visibility.Collapsed : Visibility.Visible;
            BarSegmentCanvas.Visibility = segmented ? Visibility.Visible : Visibility.Collapsed;
            DodgePanel.Margin = new Thickness(0, 4, 0, 0);
        }
    }

    private void UpdateInteriorEffects(StaminaSnapshot snap, bool isRegenerating)
    {
        string eff = _settings.InteriorEffect;
        MovingWaves.Visibility = BarMovingWaves.Visibility = eff == "Waves" ? Visibility.Visible : Visibility.Collapsed;
        WeatherCanvas.Visibility = BarWeatherCanvas.Visibility = eff == "Weather" ? Visibility.Visible : Visibility.Collapsed;
        RingParticlesCanvas.Visibility = BarParticlesCanvas.Visibility = (eff == "Flame" || eff == "Plasma") ? Visibility.Visible : Visibility.Collapsed;

        if (eff == "Waves")
        {
            double waveSpeed = isRegenerating ? (2.2 + _regenBurst * 2.5) : 0.85;
            _wavePhase = (_wavePhase + waveSpeed) % 84.0;
            WaveShift.X = -_wavePhase;
            WaveShift.Y = Math.Sin(_wavePhase / 84.0 * Math.PI * 2.0) * 2.5;
            BarWaveShift.X = -((_wavePhase * 1.5) % 154.0);
        }
        else if (eff == "Weather")
        {
            bool storm = snap.JustDodged || snap.IsInCombat;
            bool wind = !storm && snap.IsSprinting;
            bool air = !storm && !wind;

            WeatherAirGroup.Visibility = BarAirGroup.Visibility = air ? Visibility.Visible : Visibility.Collapsed;
            WeatherWindGroup.Visibility = BarWindGroup.Visibility = wind ? Visibility.Visible : Visibility.Collapsed;
            WeatherStormGroup.Visibility = BarStormGroup.Visibility = storm ? Visibility.Visible : Visibility.Collapsed;

            if (air)
            {
                _airPhase = (_airPhase + 0.35) % 84.0;
                AirShift.X = -_airPhase;
                BarAirShift.X = -((_airPhase * 1.8) % 154.0);
            }
            else if (wind)
            {
                _windPhase = (_windPhase + 4.4) % 84.0;
                WindShift.X = -_windPhase;
                BarWindShift.X = -((_windPhase * 2.2) % 154.0);
            }
            else if (storm)
            {
                var now = DateTime.Now;
                if ((now - _lastBoltUpdate).TotalMilliseconds >= 75)
                {
                    _lastBoltUpdate = now;
                    UpdateLightningBolt(RingBolt1, 84, 84, snap.JustDodged || _rng.NextDouble() < 0.45);
                    UpdateLightningBolt(RingBolt2, 84, 84, snap.JustDodged || _rng.NextDouble() < 0.35);
                    UpdateLightningBolt(BarBolt1, 154, 22, snap.JustDodged || _rng.NextDouble() < 0.45);
                }
            }
        }
        else if (eff == "Flame" || eff == "Plasma")
        {
            EnsureParticles(eff);
            UpdateParticleList(_ringParticles, 84, 84, eff == "Flame", isRegenerating || snap.IsInCombat);
            UpdateParticleList(_barParticles, 154, 22, eff == "Flame", isRegenerating || snap.IsInCombat);
        }

        if (_settings.EnableShimmer && isRegenerating)
        {
            _shimmerPos += 4.5;
            if (_shimmerPos > 200) _shimmerPos = -50;
            RingShimmer.Opacity = 0.85;
            BarShimmer.Opacity = 0.85;
            RingShimmerShift.X = _shimmerPos;
            BarShimmerShift.X = _shimmerPos;
        }
        else
        {
            RingShimmer.Opacity = 0;
            BarShimmer.Opacity = 0;
        }
    }

    private void UpdateLightningBolt(Polyline bolt, double w, double h, bool flash)
    {
        if (!flash) { bolt.Opacity = 0; return; }
        var pts = new PointCollection();
        double x = _rng.Next(8, (int)w - 8);
        double y = 0;
        pts.Add(new Point(x, y));
        int steps = 5;
        for (int i = 1; i <= steps; i++)
        {
            x = Math.Clamp(x + _rng.Next(-14, 15), 2, w - 2);
            y = (h / steps) * i;
            pts.Add(new Point(x, y));
        }
        bolt.Points = pts;
        bolt.Opacity = 0.75 + _rng.NextDouble() * 0.25;
    }

    private void EnsureParticles(string mode)
    {
        if (mode == _lastParticleMode) return;
        _lastParticleMode = mode;

        RingParticlesCanvas.Children.Clear();
        BarParticlesCanvas.Children.Clear();
        _ringParticles.Clear();
        _barParticles.Clear();

        bool isFlame = mode == "Flame";
        Color c1 = isFlame ? Color.FromRgb(0xFE, 0xF0, 0x8A) : Color.FromRgb(0xFF, 0xFF, 0xFF);
        Color c2 = isFlame ? Color.FromRgb(0xFB, 0x92, 0x3C) : Color.FromRgb(0x67, 0xE8, 0xF9);

        for (int i = 0; i < 12; i++)
        {
            double sz = _rng.Next(3, 6);
            var e1 = new Ellipse { Width = sz, Height = sz, Fill = new SolidColorBrush(i % 2 == 0 ? c1 : c2) };
            RingParticlesCanvas.Children.Add(e1);
            _ringParticles.Add(new Particle
            {
                Shape = e1,
                X = _rng.Next(0, 84), Y = _rng.Next(0, 84),
                Vx = (_rng.NextDouble() - 0.5) * 0.7,
                Vy = isFlame ? -(0.8 + _rng.NextDouble() * 1.4) : (_rng.NextDouble() - 0.5) * 0.8,
                Size = sz, Phase = _rng.NextDouble() * 6.28
            });

            var e2 = new Ellipse { Width = sz, Height = sz, Fill = new SolidColorBrush(i % 2 == 0 ? c1 : c2) };
            BarParticlesCanvas.Children.Add(e2);
            _barParticles.Add(new Particle
            {
                Shape = e2,
                X = _rng.Next(0, 154), Y = _rng.Next(0, 22),
                Vx = isFlame ? 0.6 + _rng.NextDouble() : (_rng.NextDouble() - 0.5) * 1.0,
                Vy = isFlame ? -(0.5 + _rng.NextDouble() * 0.7) : (_rng.NextDouble() - 0.5) * 0.6,
                Size = sz, Phase = _rng.NextDouble() * 6.28
            });
        }
    }

    private void UpdateParticleList(List<Particle> list, double w, double h, bool isFlame, bool boosted)
    {
        double mult = boosted ? 1.8 : 1.0;
        foreach (var pt in list)
        {
            pt.X += pt.Vx * mult;
            pt.Y += pt.Vy * mult;
            pt.Phase += 0.1;

            if (pt.Y < -4) pt.Y = h + 2;
            if (pt.Y > h + 4) pt.Y = -2;
            if (pt.X < -4) pt.X = w + 2;
            if (pt.X > w + 4) pt.X = -2;

            pt.Shape.Opacity = isFlame
                ? 0.45 + 0.5 * Math.Abs(Math.Sin(pt.Phase))
                : 0.30 + 0.65 * Math.Abs(Math.Sin(pt.Phase));
            Canvas.SetLeft(pt.Shape, pt.X);
            Canvas.SetTop(pt.Shape, pt.Y);
        }
    }

    private void EnsureDialTicks(string style, double cx, double cy, double rx, double ry, double strokeW)
    {
        string key = $"{_settings.ShowDialTicks}_{style}_{_settings.ColorTheme}_{rx:F1}_{ry:F1}";
        if (key == _lastTickKey) return;
        _lastTickKey = key;

        TickCanvas.Children.Clear();
        if (!_settings.ShowDialTicks || style == "Bar") return;

        bool isArc = style == "ArcGauge";
        int count = isArc ? 11 : 12;
        double startDeg = isArc ? 140.0 : -90.0;
        double spanDeg = isArc ? 260.0 : 360.0;
        int steps = isArc ? (count - 1) : count;

        for (int i = 0; i < count; i++)
        {
            double frac = i / (double)steps;
            double rad = (startDeg + frac * spanDeg) * Math.PI / 180.0;
            bool major = isArc ? (i % 2 == 0) : (i % 3 == 0);
            bool lowZone = isArc ? (i <= 2) : (frac > 0 && frac <= 0.25);

            double offIn = strokeW * 0.55;
            double offOut = offIn + (major ? 4.5 : 3.0);

            TickCanvas.Children.Add(new Line
            {
                X1 = cx + (rx + offIn) * Math.Cos(rad),
                Y1 = cy + (ry + offIn) * Math.Sin(rad),
                X2 = cx + (rx + offOut) * Math.Cos(rad),
                Y2 = cy + (ry + offOut) * Math.Sin(rad),
                StrokeThickness = major ? 1.5 : 1.0,
                Stroke = new SolidColorBrush(lowZone
                    ? Color.FromArgb(0xDD, 0xEF, 0x44, 0x44)
                    : (major ? Color.FromArgb(0xCC, 0xE6, 0xDA, 0xC0) : Color.FromArgb(0x77, 0xFF, 0xFF, 0xFF)))
            });
        }
    }

    private void EnsureDodgeSegments(string style, StaminaSnapshot snap, double cx, double cy, double rx, double ry, double strokeW, double barW, double barH)
    {
        int cost = Math.Max(1000, snap.ActiveDodgeCost);
        int minThreshold = (int)Math.Round(snap.Max * (_settings.DodgeMinReservePercent / 100.0));
        int reserve = Math.Max(cost, minThreshold);

        string key = $"{_settings.SegmentByDodges}_{style}_{snap.Max}_{cost}_{reserve}_{rx:F1}_{ry:F1}_{barW:F1}_{barH:F1}";
        if (key == _lastSegmentKey) return;
        _lastSegmentKey = key;

        SegmentTrackCanvas.Children.Clear();
        SegmentFillCanvas.Children.Clear();
        BarSegmentCanvas.Children.Clear();
        _segments.Clear();

        if (!_settings.SegmentByDodges || snap.Max <= 0) return;

        var cuts = new List<double> { 0.0 };
        double reserveFrac = Math.Clamp(reserve / (double)snap.Max, 0.0, 0.9);
        if (reserveFrac > 0.05) cuts.Add(reserveFrac);

        for (int s = reserve + cost; s < snap.Max; s += cost)
        {
            double f = s / (double)snap.Max;
            if (1.0 - f < (cost / (double)snap.Max) * 0.55) break;
            cuts.Add(f);
        }
        cuts.Add(1.0);

        bool isArc = style == "ArcGauge";
        bool isBar = style == "Bar";
        double startDeg = isArc ? 140.0 : -90.0;
        double spanDeg = isArc ? 260.0 : 360.0;
        double gapDeg = cuts.Count > 9 ? 3.5 : 5.5;

        for (int i = 0; i < cuts.Count - 1; i++)
        {
            double f0 = cuts[i];
            double f1 = cuts[i + 1];

            if (isBar)
            {
                double gapPx = 3.0;
                double x0 = f0 * barW + (i > 0 ? gapPx / 2.0 : 0.0);
                double x1 = f1 * barW - (i < cuts.Count - 2 ? gapPx / 2.0 : 0.0);
                double segW = Math.Max(4.0, x1 - x0);
                double segH = Math.Max(6.0, barH - 2.0);

                var track = new Border
                {
                    Width = segW, Height = segH,
                    Background = new SolidColorBrush(Color.FromArgb(0x88, 0x09, 0x0D, 0x16)),
                    CornerRadius = new CornerRadius(3), ClipToBounds = true
                };
                var fill = new Border
                {
                    Width = segW, Height = segH,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Background = BarFill.Background, CornerRadius = new CornerRadius(3)
                };
                track.Child = fill;
                Canvas.SetLeft(track, x0);
                Canvas.SetTop(track, 1);
                BarSegmentCanvas.Children.Add(track);
                _segments.Add(new SegmentItem(f0, f1, 0, 0, null, null, fill, segW));
            }
            else
            {
                double d0 = startDeg + f0 * spanDeg + ((i > 0 || !isArc) ? gapDeg / 2.0 : 0.0);
                double d1 = startDeg + f1 * spanDeg - ((i < cuts.Count - 2 || !isArc) ? gapDeg / 2.0 : 0.0);
                if (d1 <= d0 + 1.0) continue;

                double rad0 = d0 * Math.PI / 180.0;
                double rad1 = d1 * Math.PI / 180.0;
                Point p0 = new(cx + rx * Math.Cos(rad0), cy + ry * Math.Sin(rad0));
                Point p1 = new(cx + rx * Math.Cos(rad1), cy + ry * Math.Sin(rad1));

                var trackPath = new Path
                {
                    Width = cx * 2, Height = cy * 2,
                    Stroke = new SolidColorBrush(Color.FromArgb(0x88, 0x09, 0x0D, 0x16)),
                    StrokeThickness = strokeW,
                    StrokeStartLineCap = PenLineCap.Flat, StrokeEndLineCap = PenLineCap.Flat,
                    Data = new PathGeometry([new PathFigure(p0, [new ArcSegment(p1, new Size(rx, ry), 0, (d1 - d0) > 180.0, SweepDirection.Clockwise, true)], false)])
                };
                SegmentTrackCanvas.Children.Add(trackPath);

                var fillSeg = new ArcSegment(p1, new Size(rx, ry), 0, (d1 - d0) > 180.0, SweepDirection.Clockwise, true);
                var fillPath = new Path
                {
                    Width = cx * 2, Height = cy * 2,
                    Stroke = ArcPath.Stroke,
                    StrokeThickness = strokeW,
                    StrokeStartLineCap = PenLineCap.Flat, StrokeEndLineCap = PenLineCap.Flat,
                    Data = new PathGeometry([new PathFigure(p0, [fillSeg], false)])
                };
                SegmentFillCanvas.Children.Add(fillPath);

                _segments.Add(new SegmentItem(f0, f1, d0, d1, fillPath, fillSeg, null, 0));
            }
        }
    }

    private void ApplyThemeColors(double clamped)
    {
        if (clamped >= 60)
        {
            switch (_settings.ColorTheme)
            {
                case "Cyan":       SetColors(0x08, 0x91, 0xB2, 0x22, 0xD3, 0xEE, 0x06, 0xB6, 0xD4, 0x06, 0xB6, 0xD4); break;
                case "Gold":       SetColors(0xB4, 0x53, 0x09, 0xFD, 0xE0, 0x47, 0xD9, 0x77, 0x06, 0xFA, 0xCC, 0x15); break;
                case "AmberBlaze": SetColors(0xC2, 0x41, 0x0C, 0xFB, 0x92, 0x3C, 0xF5, 0x9E, 0x0B, 0xF9, 0x73, 0x16); break;
                case "Crimson":    SetColors(0x88, 0x13, 0x37, 0xFB, 0x71, 0x85, 0xE1, 0x1D, 0x48, 0xF4, 0x3F, 0x5E); break;
                case "Violet":     SetColors(0x5B, 0x21, 0xB6, 0xC0, 0x84, 0xFC, 0x7C, 0x3A, 0xED, 0xA8, 0x55, 0xF7); break;
                case "Storm":      SetColors(0x1E, 0x3A, 0x8A, 0x93, 0xC5, 0xFD, 0x3B, 0x82, 0xF6, 0x60, 0xA5, 0xFA); break;
                case "Frost":      SetColors(0x0F, 0x76, 0x6E, 0x99, 0xF6, 0xE4, 0x2D, 0xD4, 0xBF, 0x5E, 0xEA, 0xD4); break;
                case "NeonRose":   SetColors(0x9D, 0x17, 0x4D, 0xF9, 0xA8, 0xD4, 0xEC, 0x48, 0x99, 0xF4, 0x72, 0xB6); break;
                default:           SetColors(0x15, 0x80, 0x3D, 0x4A, 0xDE, 0x80, 0x16, 0xA3, 0x4A, 0x22, 0xC5, 0x5E); break;
            }
        }
        else if (clamped >= 26)
        {
            SetColors(0xB4, 0x53, 0x09, 0xFB, 0xBF, 0x24, 0xF5, 0x9E, 0x0B, 0xF5, 0x9E, 0x0B);
        }
        else
        {
            SetColors(0x99, 0x1B, 0x1B, 0xF8, 0x71, 0x71, 0xEF, 0x44, 0x44, 0xEF, 0x44, 0x44);
        }
    }

    private void SetColors(byte r1, byte g1, byte b1, byte r2, byte g2, byte b2, byte r3, byte g3, byte b3, byte rg, byte gg, byte bg)
    {
        BaseStop1.Color = BarStop1.Color = Color.FromRgb(r1, g1, b1);
        BaseStop2.Color = BarStop2.Color = Color.FromRgb(r2, g2, b2);
        BaseStop3.Color = BarStop3.Color = Color.FromRgb(r3, g3, b3);
        OuterGlow.Color = BarOuterGlow.Color = Color.FromRgb(rg, gg, bg);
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

    private static void UpdateArc(Path path, ArcSegment seg, double percent, double startDeg, double maxSweep, double cx, double cy, double rx, double ry, out Point endPoint)
    {
        if (percent <= 0.5)
        {
            path.Visibility = Visibility.Collapsed;
            endPoint = new Point(cx, cy - ry);
            return;
        }

        path.Visibility = Visibility.Visible;
        double sweepDeg = Math.Min(maxSweep, (percent / 100.0) * maxSweep);
        double rad = (startDeg + sweepDeg) * Math.PI / 180.0;
        endPoint = new Point(cx + rx * Math.Cos(rad), cy + ry * Math.Sin(rad));
        seg.Point = endPoint;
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