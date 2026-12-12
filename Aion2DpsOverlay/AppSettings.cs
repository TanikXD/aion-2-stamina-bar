using System.IO;
using System.Text.Json;

namespace Aion2DpsOverlay;

public class AppSettings
{
    public int ConfigVersion { get; set; } = 10;
    public string Language { get; set; } = "ru";
    public bool EnableStaminaRing { get; set; } = true;
    public bool HideOutsideGame { get; set; } = true;

    // Автообновление
    public bool CheckUpdatesOnStartup { get; set; } = true;
    public string SkippedUpdateVersion { get; set; } = "";

    // Режимы отображения
    public bool UseStraightBar { get; set; } = false;
    public bool AlwaysShowStamina { get; set; } = false;

    // Свободная трансформация пропорций
    public bool EnableTransform { get; set; } = false;
    public double RingScaleX { get; set; } = 1.0;
    public double RingScaleY { get; set; } = 1.0;

    // Внешний вид
    public double RingScale { get; set; } = 1.0;
    public double RingMaxOpacity { get; set; } = 1.0;
    public bool HideWhenFull { get; set; } = true;
    public double HideDelaySec { get; set; } = 2.0;
    public bool ShowPercentText { get; set; } = true;
    public bool ShowCalibrationIcon { get; set; } = true;
    public bool EnableWaves { get; set; } = true;
    public bool EnableGhostTrail { get; set; } = true;
    public bool EnableFloating { get; set; } = false;
    public string ColorTheme { get; set; } = "Green";

    // Доджи: Мир vs Бой
    public bool ShowDodgeCount { get; set; } = true;
    public bool ShowDodgeRecharge { get; set; } = true;
    public bool ShowDodgeTimer { get; set; } = true;
    public bool AutoDetectDodgeCost { get; set; } = true;
    public int DodgeCostPeace { get; set; } = 10_000;
    public int DodgeCostCombat { get; set; } = 25_000;
    public double DodgeMinReservePercent { get; set; } = 22.0;
    public double CombatDurationSec { get; set; } = 5.0;

    // Привязка и пресеты
    public bool AnchorToCharacter { get; set; } = true;
    public string AnchorPreset { get; set; } = "Shoulder";
    public double AnchorOffsetX { get; set; } = -115.0;
    public double AnchorOffsetY { get; set; } = -25.0;

    // Координаты окна
    public double? StaminaLeft { get; set; }
    public double? StaminaTop { get; set; }

    private static string FilePath => Path.Combine(AppContext.BaseDirectory, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath));
                if (loaded != null)
                {
                    if (loaded.ConfigVersion < 10)
                    {
                        loaded.ConfigVersion = 10;
                        loaded.CheckUpdatesOnStartup = true;
                        loaded.Save();
                    }
                    return loaded;
                }
            }
        }
        catch { }

        var def = new AppSettings();
        def.Save();
        return def;
    }

    public void Save()
    {
        try
        {
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}