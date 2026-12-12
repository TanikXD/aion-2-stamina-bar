using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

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

    private void LoadToUi()
    {
        _loading = true;

        foreach (var child in LangPanel.Children)
        {
            if (child is RadioButton rb && rb.Tag is string code)
                rb.IsChecked = code == _settings.Language;
        }

        ChkEnableStamina.IsChecked = _settings.EnableStaminaRing;
        ChkHideOutside.IsChecked = _settings.HideOutsideGame;
        ChkCheckUpdates.IsChecked = _settings.CheckUpdatesOnStartup;
        ChkStraightBar.IsChecked = _settings.UseStraightBar;
        ChkAlwaysShow.IsChecked = _settings.AlwaysShowStamina;

        ChkTransform.IsChecked = _settings.EnableTransform;
        PanelTransform.Visibility = _settings.EnableTransform ? Visibility.Visible : Visibility.Collapsed;
        SldScaleX.Value = _settings.RingScaleX;
        SldScaleY.Value = _settings.RingScaleY;

        ChkFloating.IsChecked = _settings.EnableFloating;
        ChkWaves.IsChecked = _settings.EnableWaves;
        ChkTrail.IsChecked = _settings.EnableGhostTrail;
        ChkPercent.IsChecked = _settings.ShowPercentText;
        ChkCalib.IsChecked = _settings.ShowCalibrationIcon;
        ChkHideWhenFull.IsChecked = _settings.HideWhenFull;

        SldHideDelay.Value = _settings.HideDelaySec;
        SldScale.Value = _settings.RingScale;
        SldOpacity.Value = _settings.RingMaxOpacity;

        RbGreen.IsChecked = _settings.ColorTheme == "Green";
        RbCyan.IsChecked = _settings.ColorTheme == "Cyan";
        RbGold.IsChecked = _settings.ColorTheme == "Gold";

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
        _settings.UseStraightBar = ChkStraightBar.IsChecked == true;
        _settings.AlwaysShowStamina = ChkAlwaysShow.IsChecked == true;

        _settings.EnableTransform = ChkTransform.IsChecked == true;
        PanelTransform.Visibility = _settings.EnableTransform ? Visibility.Visible : Visibility.Collapsed;
        _settings.RingScaleX = SldScaleX.Value;
        _settings.RingScaleY = SldScaleY.Value;

        _settings.EnableFloating = ChkFloating.IsChecked == true;
        _settings.EnableWaves = ChkWaves.IsChecked == true;
        _settings.EnableGhostTrail = ChkTrail.IsChecked == true;
        _settings.ShowPercentText = ChkPercent.IsChecked == true;
        _settings.ShowCalibrationIcon = ChkCalib.IsChecked == true;
        _settings.HideWhenFull = ChkHideWhenFull.IsChecked == true;

        _settings.HideDelaySec = SldHideDelay.Value;
        _settings.RingScale = SldScale.Value;
        _settings.RingMaxOpacity = SldOpacity.Value;

        if (RbCyan.IsChecked == true) _settings.ColorTheme = "Cyan";
        else if (RbGold.IsChecked == true) _settings.ColorTheme = "Gold";
        else _settings.ColorTheme = "Green";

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
        TxtSecLang.Text = Loc.T(l, "SecLang");
        TxtSecAppear.Text = Loc.T(l, "SecAppear");

        ChkEnableStamina.Content = Loc.T(l, "ChkStamina");
        ChkHideOutside.Content = Loc.T(l, "ChkHideOutside");
        ChkCheckUpdates.Content = Loc.T(l, "ChkUpdates");
        ChkStraightBar.Content = Loc.T(l, "ChkStraightBar");
        ChkAlwaysShow.Content = Loc.T(l, "ChkAlwaysShow");
        ChkTransform.Content = Loc.T(l, "ChkTransform");
        ChkFloating.Content = Loc.T(l, "ChkFloating");

        ChkWaves.Content = Loc.T(l, "ChkWaves");
        ChkTrail.Content = Loc.T(l, "ChkTrail");
        ChkPercent.Content = Loc.T(l, "ChkPercent");
        ChkCalib.Content = Loc.T(l, "ChkCalib");
        ChkHideWhenFull.Content = Loc.T(l, "ChkHideFull");

        TxtTheme.Text = Loc.T(l, "LblTheme");
        RbGreen.Content = Loc.T(l, "ThemeGreen");
        RbCyan.Content = Loc.T(l, "ThemeCyan");
        RbGold.Content = Loc.T(l, "ThemeGold");

        TxtSecDodges.Text = Loc.T(l, "SecDodges");
        ChkDodgeCount.Content = Loc.T(l, "ChkDodgeCount");
        ChkDodgeRecharge.Content = Loc.T(l, "ChkDodgeBar");
        ChkDodgeTimer.Content = Loc.T(l, "ChkDodgeTimer");
        ChkAutoDodge.Content = Loc.T(l, "ChkAutoDodge");

        BtnReset.Content = Loc.T(l, "BtnReset");
        BtnExitApp.Content = Loc.T(l, "BtnExitApp");
        BtnDone.Content = Loc.T(l, "BtnDone");
        UpdateLabels();
    }

    private void UpdateLabels()
    {
        string l = _settings.Language;
        TxtHideDelay.Text = $"{Loc.T(l, "LblHideDelay")} {SldHideDelay.Value:F1}{Loc.T(l, "Sec")}";
        TxtScale.Text = $"{Loc.T(l, "LblScale")} {SldScale.Value * 100:F0}%";
        TxtOpacity.Text = $"{Loc.T(l, "LblOpacity")} {SldOpacity.Value * 100:F0}%";
        TxtScaleX.Text = $"{Loc.T(l, "LblScaleX")} {SldScaleX.Value * 100:F0}%";
        TxtScaleY.Text = $"{Loc.T(l, "LblScaleY")} {SldScaleY.Value * 100:F0}%";
        TxtDodgePeace.Text = $"{Loc.T(l, "LblDodgePeace")} {(int)SldDodgePeace.Value:N0}";
        TxtDodgeCombat.Text = $"{Loc.T(l, "LblDodgeCombat")} {(int)SldDodgeCombat.Value:N0}";
        TxtDodgeReserve.Text = $"{Loc.T(l, "LblDodgeReserve")} {(int)SldDodgeReserve.Value}%";
    }

    private void ResetDefaults_Click(object sender, RoutedEventArgs e)
    {
        var def = new AppSettings { Language = _settings.Language };
        _settings.EnableStaminaRing = def.EnableStaminaRing;
        _settings.HideOutsideGame = def.HideOutsideGame;
        _settings.CheckUpdatesOnStartup = def.CheckUpdatesOnStartup;
        _settings.SkippedUpdateVersion = "";
        _settings.UseStraightBar = def.UseStraightBar;
        _settings.AlwaysShowStamina = def.AlwaysShowStamina;
        _settings.EnableTransform = def.EnableTransform;
        _settings.RingScaleX = def.RingScaleX;
        _settings.RingScaleY = def.RingScaleY;
        _settings.EnableFloating = def.EnableFloating;
        _settings.EnableWaves = def.EnableWaves;
        _settings.EnableGhostTrail = def.EnableGhostTrail;
        _settings.ShowPercentText = def.ShowPercentText;
        _settings.ShowCalibrationIcon = def.ShowCalibrationIcon;
        _settings.HideWhenFull = def.HideWhenFull;
        _settings.HideDelaySec = def.HideDelaySec;
        _settings.RingScale = def.RingScale;
        _settings.RingMaxOpacity = def.RingMaxOpacity;
        _settings.ColorTheme = def.ColorTheme;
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

    private void ExitApp_Click(object sender, RoutedEventArgs e)
    {
        Application.Current.Shutdown();
    }

    private void Header_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}