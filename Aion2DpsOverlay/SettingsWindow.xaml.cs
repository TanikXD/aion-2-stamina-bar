using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Aion2DpsOverlay;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _settings;
    private readonly Action _onChanged;
    private bool _loading = true;

    public SettingsWindow(AppSettings settings, Action onChanged)
    {
        InitializeComponent();
        _settings = settings;
        _onChanged = onChanged;
        LoadToUi();
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (PageGeneral == null || PageGauge == null || PageThemes == null || PageDodges == null || PageAbout == null) return;

        PageGeneral.Visibility = NavGeneral.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageGauge.Visibility = NavGauge.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageThemes.Visibility = NavThemes.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageDodges.Visibility = NavDodges.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageAbout.Visibility = NavAbout.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void LoadToUi()
    {
        _loading = true;

        foreach (var child in LangPanel.Children)
        {
            if (child is RadioButton rb && rb.Tag is string code)
                rb.IsChecked = code == _settings.Language;
        }

        // 1. Общие
        ChkEnableStamina.IsChecked = _settings.EnableStaminaRing;
        ChkHideOutside.IsChecked = _settings.HideOutsideGame;
        ChkCheckUpdates.IsChecked = _settings.CheckUpdatesOnStartup;

        // 2. Шкала
        RbStyleRing.IsChecked = _settings.GaugeStyle == "Ring";
        RbStyleArc.IsChecked = _settings.GaugeStyle == "ArcGauge";
        RbStyleBar.IsChecked = _settings.GaugeStyle == "Bar";

        ChkAlwaysShow.IsChecked = _settings.AlwaysShowStamina;
        ChkHideWhenFull.IsChecked = _settings.HideWhenFull;
        SldHideDelay.Value = Math.Clamp(_settings.HideDelaySec, SldHideDelay.Minimum, SldHideDelay.Maximum);

        ChkPercent.IsChecked = _settings.ShowPercentText;
        ChkSeparateNum.IsChecked = _settings.SeparateNumbers;
        PanelNumScale.Visibility = _settings.SeparateNumbers ? Visibility.Visible : Visibility.Collapsed;
        SldNumScale.Value = Math.Clamp(_settings.NumbersScale, SldNumScale.Minimum, SldNumScale.Maximum);

        SldScale.Value = Math.Clamp(_settings.RingScale, SldScale.Minimum, SldScale.Maximum);
        SldOpacity.Value = Math.Clamp(_settings.RingMaxOpacity, SldOpacity.Minimum, SldOpacity.Maximum);

        ChkTransform.IsChecked = _settings.EnableTransform;
        PanelTransform.Visibility = _settings.EnableTransform ? Visibility.Visible : Visibility.Collapsed;
        SldScaleX.Value = Math.Clamp(_settings.RingScaleX, SldScaleX.Minimum, SldScaleX.Maximum);
        SldScaleY.Value = Math.Clamp(_settings.RingScaleY, SldScaleY.Minimum, SldScaleY.Maximum);

        // 3. Темы центра
        RbCenterDefault.IsChecked = _settings.CenterTheme == "Default";
        RbCenterHollow.IsChecked = _settings.CenterTheme == "Hollow";
        RbCenterAbyss.IsChecked = _settings.CenterTheme == "Abyss";
        RbCenterDaeva.IsChecked = _settings.CenterTheme == "Daeva";
        RbCenterCore.IsChecked = _settings.CenterTheme == "Core";

        // Стихии внутри
        RbEffWaves.IsChecked = _settings.InteriorEffect == "Waves";
        RbEffWeather.IsChecked = _settings.InteriorEffect == "Weather";
        RbEffFlame.IsChecked = _settings.InteriorEffect == "Flame";
        RbEffPlasma.IsChecked = _settings.InteriorEffect == "Plasma";
        RbEffNone.IsChecked = _settings.InteriorEffect == "None";

        // Цвета
        RbGreen.IsChecked = _settings.ColorTheme == "Green";
        RbCyan.IsChecked = _settings.ColorTheme == "Cyan";
        RbGold.IsChecked = _settings.ColorTheme == "Gold";
        RbBlaze.IsChecked = _settings.ColorTheme == "AmberBlaze";
        RbCrimson.IsChecked = _settings.ColorTheme == "Crimson";
        RbViolet.IsChecked = _settings.ColorTheme == "Violet";
        RbStorm.IsChecked = _settings.ColorTheme == "Storm";
        RbFrost.IsChecked = _settings.ColorTheme == "Frost";
        RbRose.IsChecked = _settings.ColorTheme == "NeonRose";

        ChkSegment.IsChecked = _settings.SegmentByDodges;
        ChkShimmer.IsChecked = _settings.EnableShimmer;
        ChkTrail.IsChecked = _settings.EnableGhostTrail;
        ChkGlow.IsChecked = _settings.EnableGlow;
        ChkLowPulse.IsChecked = _settings.EnableLowPulse;
        ChkTicks.IsChecked = _settings.ShowDialTicks;
        ChkTip.IsChecked = _settings.ShowGaugeTip;
        ChkFloating.IsChecked = _settings.EnableFloating;
        ChkCalib.IsChecked = _settings.ShowCalibrationIcon;

        // 4. Доджи
        ChkDodgeCount.IsChecked = _settings.ShowDodgeCount;
        ChkDodgeRecharge.IsChecked = _settings.ShowDodgeRecharge;
        ChkDodgeTimer.IsChecked = _settings.ShowDodgeTimer;
        ChkAutoDodge.IsChecked = _settings.AutoDetectDodgeCost;
        SldDodgePeace.Value = Math.Clamp(_settings.DodgeCostPeace, SldDodgePeace.Minimum, SldDodgePeace.Maximum);
        SldDodgeCombat.Value = Math.Clamp(_settings.DodgeCostCombat, SldDodgeCombat.Minimum, SldDodgeCombat.Maximum);
        SldDodgeReserve.Value = Math.Clamp(_settings.DodgeMinReservePercent, SldDodgeReserve.Minimum, SldDodgeReserve.Maximum);

        ApplyLanguage();
        _loading = false;
    }

    private void Lang_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if (sender is RadioButton rb && rb.Tag is string code)
        {
            _settings.Language = code;
            _settings.Save();
            ApplyLanguage();
            _onChanged();
        }
    }

    private void AnyChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;

        _settings.EnableStaminaRing = ChkEnableStamina.IsChecked == true;
        _settings.HideOutsideGame = ChkHideOutside.IsChecked == true;
        _settings.CheckUpdatesOnStartup = ChkCheckUpdates.IsChecked == true;

        if (RbStyleArc.IsChecked == true) _settings.GaugeStyle = "ArcGauge";
        else if (RbStyleBar.IsChecked == true) _settings.GaugeStyle = "Bar";
        else _settings.GaugeStyle = "Ring";

        _settings.AlwaysShowStamina = ChkAlwaysShow.IsChecked == true;
        _settings.HideWhenFull = ChkHideWhenFull.IsChecked == true;
        _settings.HideDelaySec = SldHideDelay.Value;

        _settings.ShowPercentText = ChkPercent.IsChecked == true;
        _settings.SeparateNumbers = ChkSeparateNum.IsChecked == true;
        PanelNumScale.Visibility = _settings.SeparateNumbers ? Visibility.Visible : Visibility.Collapsed;
        _settings.NumbersScale = SldNumScale.Value;

        _settings.RingScale = SldScale.Value;
        _settings.RingMaxOpacity = SldOpacity.Value;

        _settings.EnableTransform = ChkTransform.IsChecked == true;
        PanelTransform.Visibility = _settings.EnableTransform ? Visibility.Visible : Visibility.Collapsed;
        _settings.RingScaleX = SldScaleX.Value;
        _settings.RingScaleY = SldScaleY.Value;

        // Тема центра
        if (RbCenterHollow.IsChecked == true) _settings.CenterTheme = "Hollow";
        else if (RbCenterAbyss.IsChecked == true) _settings.CenterTheme = "Abyss";
        else if (RbCenterDaeva.IsChecked == true) _settings.CenterTheme = "Daeva";
        else if (RbCenterCore.IsChecked == true) _settings.CenterTheme = "Core";
        else _settings.CenterTheme = "Default";

        // Стихия внутри
        if (RbEffWeather.IsChecked == true) _settings.InteriorEffect = "Weather";
        else if (RbEffFlame.IsChecked == true) _settings.InteriorEffect = "Flame";
        else if (RbEffPlasma.IsChecked == true) _settings.InteriorEffect = "Plasma";
        else if (RbEffNone.IsChecked == true) _settings.InteriorEffect = "None";
        else _settings.InteriorEffect = "Waves";

        _settings.EnableWaves = _settings.InteriorEffect == "Waves";

        // Цвета
        if (RbCyan.IsChecked == true) _settings.ColorTheme = "Cyan";
        else if (RbGold.IsChecked == true) _settings.ColorTheme = "Gold";
        else if (RbBlaze.IsChecked == true) _settings.ColorTheme = "AmberBlaze";
        else if (RbCrimson.IsChecked == true) _settings.ColorTheme = "Crimson";
        else if (RbViolet.IsChecked == true) _settings.ColorTheme = "Violet";
        else if (RbStorm.IsChecked == true) _settings.ColorTheme = "Storm";
        else if (RbFrost.IsChecked == true) _settings.ColorTheme = "Frost";
        else if (RbRose.IsChecked == true) _settings.ColorTheme = "NeonRose";
        else _settings.ColorTheme = "Green";

        _settings.SegmentByDodges = ChkSegment.IsChecked == true;
        _settings.EnableShimmer = ChkShimmer.IsChecked == true;
        _settings.EnableGhostTrail = ChkTrail.IsChecked == true;
        _settings.EnableGlow = ChkGlow.IsChecked == true;
        _settings.EnableLowPulse = ChkLowPulse.IsChecked == true;
        _settings.ShowDialTicks = ChkTicks.IsChecked == true;
        _settings.ShowGaugeTip = ChkTip.IsChecked == true;
        _settings.EnableFloating = ChkFloating.IsChecked == true;
        _settings.ShowCalibrationIcon = ChkCalib.IsChecked == true;

        _settings.ShowDodgeCount = ChkDodgeCount.IsChecked == true;
        _settings.ShowDodgeRecharge = ChkDodgeRecharge.IsChecked == true;
        _settings.ShowDodgeTimer = ChkDodgeTimer.IsChecked == true;
        _settings.AutoDetectDodgeCost = ChkAutoDodge.IsChecked == true;
        _settings.DodgeCostPeace = (int)SldDodgePeace.Value;
        _settings.DodgeCostCombat = (int)SldDodgeCombat.Value;
        _settings.DodgeMinReservePercent = SldDodgeReserve.Value;

        UpdateLabels();
        _settings.Save();
        _onChanged();
    }

    private void ApplyLanguage()
    {
        string l = _settings.Language;
        TxtTitle.Text = Loc.T(l, "SetTitle");

        NavGeneral.Content = Loc.T(l, "CatGeneral");
        NavGauge.Content = Loc.T(l, "CatGauge");
        NavThemes.Content = Loc.T(l, "CatThemes");
        NavDodges.Content = Loc.T(l, "CatDodges");
        NavAbout.Content = Loc.T(l, "CatAbout");

        TxtSecApp.Text = Loc.T(l, "SecApp");
        ChkEnableStamina.Content = Loc.T(l, "ChkStamina");
        ChkHideOutside.Content = Loc.T(l, "ChkHideOutside");
        ChkCheckUpdates.Content = Loc.T(l, "ChkUpdates");
        TxtSecLang.Text = Loc.T(l, "SecLang");

        TxtLblStyle.Text = Loc.T(l, "LblStyle");
        RbStyleRing.Content = Loc.T(l, "StyleRing");
        RbStyleArc.Content = Loc.T(l, "StyleArc");
        RbStyleBar.Content = Loc.T(l, "StyleBar");

        ChkAlwaysShow.Content = Loc.T(l, "ChkAlwaysShow");
        ChkHideWhenFull.Content = Loc.T(l, "ChkHideFull");
        ChkPercent.Content = Loc.T(l, "ChkPercent");
        ChkSeparateNum.Content = Loc.T(l, "ChkSeparateNum");
        ChkTransform.Content = Loc.T(l, "ChkTransform");

        TxtLblCenterTheme.Text = Loc.T(l, "LblCenterTheme");
        RbCenterDefault.Content = Loc.T(l, "CenterDefault");
        RbCenterHollow.Content = Loc.T(l, "CenterHollow");
        RbCenterAbyss.Content = Loc.T(l, "CenterAbyss");
        RbCenterDaeva.Content = Loc.T(l, "CenterDaeva");
        RbCenterCore.Content = Loc.T(l, "CenterCore");

        TxtLblInterior.Text = Loc.T(l, "LblInterior");
        RbEffWaves.Content = Loc.T(l, "EffWaves");
        RbEffWeather.Content = Loc.T(l, "EffWeather");
        RbEffFlame.Content = Loc.T(l, "EffFlame");
        RbEffPlasma.Content = Loc.T(l, "EffPlasma");
        RbEffNone.Content = Loc.T(l, "EffNone");

        TxtLblTheme.Text = Loc.T(l, "LblTheme");
        RbGreen.Content = Loc.T(l, "ThemeGreen");
        RbCyan.Content = Loc.T(l, "ThemeCyan");
        RbGold.Content = Loc.T(l, "ThemeGold");
        RbBlaze.Content = Loc.T(l, "ThemeBlaze");
        RbCrimson.Content = Loc.T(l, "ThemeCrimson");
        RbViolet.Content = Loc.T(l, "ThemeViolet");
        RbStorm.Content = Loc.T(l, "ThemeStorm");
        RbFrost.Content = Loc.T(l, "ThemeFrost");
        RbRose.Content = Loc.T(l, "ThemeRose");

        TxtSecEffects.Text = Loc.T(l, "SecEffects");
        ChkSegment.Content = Loc.T(l, "ChkSegment");
        ChkShimmer.Content = Loc.T(l, "ChkShimmer");
        ChkTrail.Content = Loc.T(l, "ChkTrail");
        ChkGlow.Content = Loc.T(l, "ChkGlow");
        ChkLowPulse.Content = Loc.T(l, "ChkLowPulse");
        ChkTicks.Content = Loc.T(l, "ChkTicks");
        ChkTip.Content = Loc.T(l, "ChkTip");
        ChkFloating.Content = Loc.T(l, "ChkFloating");
        ChkCalib.Content = Loc.T(l, "ChkCalib");

        TxtSecDodges.Text = Loc.T(l, "SecDodges");
        ChkDodgeCount.Content = Loc.T(l, "ChkDodgeCount");
        ChkDodgeRecharge.Content = Loc.T(l, "ChkDodgeBar");
        ChkDodgeTimer.Content = Loc.T(l, "ChkDodgeTimer");
        ChkAutoDodge.Content = Loc.T(l, "ChkAutoDodge");

        TxtSecAbout.Text = Loc.T(l, "SecAbout");
        TxtAuthorInfo.Text = Loc.T(l, "LblAuthor");
        BtnCheckNow.Content = Loc.T(l, "BtnCheckNow");
        BtnPatreon.Content = Loc.T(l, "BtnPatreon");
        BtnGitHub.Content = Loc.T(l, "BtnGitHub");

        BtnReset.Content = Loc.T(l, "BtnReset");
        BtnExitApp.Content = Loc.T(l, "BtnExitApp");
        BtnDone.Content = Loc.T(l, "BtnDone");
        UpdateLabels();
    }

    private void UpdateLabels()
    {
        string l = _settings.Language;
        TxtHideDelay.Text = $"{Loc.T(l, "LblHideDelay")} {SldHideDelay.Value:F1}{Loc.T(l, "Sec")}";
        TxtNumScale.Text = $"{Loc.T(l, "LblNumScale")} {SldNumScale.Value * 100:F0}%";
        TxtScale.Text = $"{Loc.T(l, "LblScale")} {SldScale.Value * 100:F0}%";
        TxtOpacity.Text = $"{Loc.T(l, "LblOpacity")} {SldOpacity.Value * 100:F0}%";
        TxtScaleX.Text = $"{Loc.T(l, "LblScaleX")} {SldScaleX.Value * 100:F0}%";
        TxtScaleY.Text = $"{Loc.T(l, "LblScaleY")} {SldScaleY.Value * 100:F0}%";
        TxtDodgePeace.Text = $"{Loc.T(l, "LblDodgePeace")} {(int)SldDodgePeace.Value:N0}";
        TxtDodgeCombat.Text = $"{Loc.T(l, "LblDodgeCombat")} {(int)SldDodgeCombat.Value:N0}";
        TxtDodgeReserve.Text = $"{Loc.T(l, "LblDodgeReserve")} {(int)SldDodgeReserve.Value}%";
    }

    private async void CheckNow_Click(object sender, RoutedEventArgs e)
    {
        string l = _settings.Language;
        TxtUpdateStatus.Visibility = Visibility.Visible;
        TxtUpdateStatus.Text = Loc.T(l, "MsgChecking");
        TxtUpdateStatus.Foreground = new SolidColorBrush(Color.FromRgb(0x93, 0xC5, 0xFD));
        BtnCheckNow.IsEnabled = false;

        var info = await UpdateChecker.CheckAsync();
        BtnCheckNow.IsEnabled = true;

        if (info != null)
        {
            TxtUpdateStatus.Text = $"v{info.Version}!";
            TxtUpdateStatus.Foreground = new SolidColorBrush(Color.FromRgb(0x86, 0xEF, 0xAC));
            new UpdateWindow(info, _settings).Show();
        }
        else
        {
            TxtUpdateStatus.Text = Loc.T(l, "MsgLatest");
            TxtUpdateStatus.Foreground = new SolidColorBrush(Color.FromRgb(0x86, 0xEF, 0xAC));
        }
    }

    private void Patreon_Click(object sender, RoutedEventArgs e) =>
        OpenUrl("https://www.patreon.com/cw/TanikXD");

    private void GitHub_Click(object sender, RoutedEventArgs e) =>
        OpenUrl("https://github.com/TanikXD/aion-2-stamina-bar");

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { }
    }

    private void ResetDefaults_Click(object sender, RoutedEventArgs e)
    {
        var def = new AppSettings { Language = _settings.Language };
        _settings.EnableStaminaRing = def.EnableStaminaRing;
        _settings.HideOutsideGame = def.HideOutsideGame;
        _settings.CheckUpdatesOnStartup = def.CheckUpdatesOnStartup;
        _settings.SkippedUpdateVersion = "";
        _settings.GaugeStyle = def.GaugeStyle;
        _settings.AlwaysShowStamina = def.AlwaysShowStamina;
        _settings.HideWhenFull = def.HideWhenFull;
        _settings.HideDelaySec = def.HideDelaySec;
        _settings.ShowPercentText = def.ShowPercentText;
        _settings.SeparateNumbers = def.SeparateNumbers;
        _settings.NumbersScale = def.NumbersScale;
        _settings.RingScale = def.RingScale;
        _settings.RingMaxOpacity = def.RingMaxOpacity;
        _settings.EnableTransform = def.EnableTransform;
        _settings.RingScaleX = def.RingScaleX;
        _settings.RingScaleY = def.RingScaleY;
        _settings.CenterTheme = def.CenterTheme;
        _settings.InteriorEffect = def.InteriorEffect;
        _settings.EnableWaves = def.EnableWaves;
        _settings.ColorTheme = def.ColorTheme;
        _settings.SegmentByDodges = def.SegmentByDodges;
        _settings.EnableShimmer = def.EnableShimmer;
        _settings.EnableGhostTrail = def.EnableGhostTrail;
        _settings.EnableGlow = def.EnableGlow;
        _settings.EnableLowPulse = def.EnableLowPulse;
        _settings.ShowDialTicks = def.ShowDialTicks;
        _settings.ShowGaugeTip = def.ShowGaugeTip;
        _settings.EnableFloating = def.EnableFloating;
        _settings.ShowCalibrationIcon = def.ShowCalibrationIcon;
        _settings.ShowDodgeCount = def.ShowDodgeCount;
        _settings.ShowDodgeRecharge = def.ShowDodgeRecharge;
        _settings.ShowDodgeTimer = def.ShowDodgeTimer;
        _settings.AutoDetectDodgeCost = def.AutoDetectDodgeCost;
        _settings.DodgeCostPeace = def.DodgeCostPeace;
        _settings.DodgeCostCombat = def.DodgeCostCombat;
        _settings.DodgeMinReservePercent = def.DodgeMinReservePercent;

        _settings.Save();
        LoadToUi();
        _onChanged();
    }

    private void ExitApp_Click(object sender, RoutedEventArgs e) => Application.Current.Shutdown();

    private void Header_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}