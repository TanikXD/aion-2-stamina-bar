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
        ChkAnchor.IsChecked = _settings.AnchorToCharacter;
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

    private void PresetShoulder_Click(object sender, RoutedEventArgs e)
    {
        _settings.AnchorToCharacter = true;
        _settings.AnchorPreset = "Shoulder";
        _settings.AnchorOffsetX = -115.0;
        _settings.AnchorOffsetY = -25.0;
        _settings.Save();
        ChkAnchor.IsChecked = true;
        _onChanged();
    }

    private void PresetBottomLeft_Click(object sender, RoutedEventArgs e)
    {
        _settings.AnchorToCharacter = true;
        _settings.AnchorPreset = "BottomLeft";
        _settings.AnchorOffsetX = -135.0;
        _settings.AnchorOffsetY = 70.0;
        _settings.Save();
        ChkAnchor.IsChecked = true;
        _onChanged();
    }

    private void PresetHud_Click(object sender, RoutedEventArgs e)
    {
        _settings.AnchorToCharacter = true;
        _settings.AnchorPreset = "HudCenter";
        _settings.AnchorOffsetX = 0.0;
        _settings.AnchorOffsetY = 310.0;
        _settings.Save();
        ChkAnchor.IsChecked = true;
        _onChanged();
    }

    private void AnyChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;

        _settings.EnableStaminaRing = ChkEnableStamina.IsChecked == true;
        _settings.HideOutsideGame = ChkHideOutside.IsChecked == true;
        _settings.AnchorToCharacter = ChkAnchor.IsChecked == true;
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
        ChkAnchor.Content = Loc.T(l, "ChkAnchor");
        ChkFloating.Content = Loc.T(l, "ChkFloating");

        BtnPresetShoulder.Content = Loc.T(l, "PresetShoulder");
        BtnPresetBottomLeft.Content = Loc.T(l, "PresetBottomLeft");
        BtnPresetHud.Content = Loc.T(l, "PresetHud");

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
        BtnDone.Content = Loc.T(l, "BtnDone");
        UpdateLabels();
    }

    private void UpdateLabels()
    {
        string l = _settings.Language;
        TxtHideDelay.Text = $"{Loc.T(l, "LblHideDelay")} {SldHideDelay.Value:F1}{Loc.T(l, "Sec")}";
        TxtScale.Text = $"{Loc.T(l, "LblScale")} {SldScale.Value * 100:F0}%";
        TxtOpacity.Text = $"{Loc.T(l, "LblOpacity")} {SldOpacity.Value * 100:F0}%";
        TxtDodgePeace.Text = $"{Loc.T(l, "LblDodgePeace")} {(int)SldDodgePeace.Value:N0}";
        TxtDodgeCombat.Text = $"{Loc.T(l, "LblDodgeCombat")} {(int)SldDodgeCombat.Value:N0}";
        TxtDodgeReserve.Text = $"{Loc.T(l, "LblDodgeReserve")} {(int)SldDodgeReserve.Value}%";
    }

    private void ResetDefaults_Click(object sender, RoutedEventArgs e)
    {
        var def = new AppSettings { Language = _settings.Language };
        _settings.EnableStaminaRing = def.EnableStaminaRing;
        _settings.HideOutsideGame = def.HideOutsideGame;
        _settings.AnchorToCharacter = def.AnchorToCharacter;
        _settings.AnchorPreset = def.AnchorPreset;
        _settings.AnchorOffsetX = def.AnchorOffsetX;
        _settings.AnchorOffsetY = def.AnchorOffsetY;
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

    private void Header_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}