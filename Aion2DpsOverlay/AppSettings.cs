using System.IO;
using System.Text.Json;

namespace Aion2DpsOverlay;

public class AppSettings
{
    public int ConfigVersion { get; set; } = 14;
    public string Language { get; set; } = "ru";
    public bool EnableStaminaRing { get; set; } = true;
    public bool HideOutsideGame { get; set; } = true;

    // Автообновление
    public bool CheckUpdatesOnStartup { get; set; } = true;
    public string SkippedUpdateVersion { get; set; } = "";

    // Шкала и цифры
    public string GaugeStyle { get; set; } = "Ring"; // Ring, ArcGauge, Bar
    public bool UseStraightBar { get; set; } = false;
    public bool AlwaysShowStamina { get; set; } = false;
    public bool HideWhenFull { get; set; } = true;
    public double HideDelaySec { get; set; } = 2.0;

    public bool ShowPercentText { get; set; } = true;
    public bool SeparateNumbers { get; set; } = false;
    public double NumbersScale { get; set; } = 1.0;

    public bool EnableTransform { get; set; } = false;
    public double RingScale { get; set; } = 1.0;
    public double RingScaleX { get; set; } = 1.0;
    public double RingScaleY { get; set; } = 1.0;
    public double RingMaxOpacity { get; set; } = 1.0;

    // Темы и внутренние эффекты
    public string ColorTheme { get; set; } = "Green";      // Green, Cyan, Gold, AmberBlaze, Crimson, Violet, Storm, Frost, NeonRose
    public string InteriorEffect { get; set; } = "Waves";  // Waves, Weather, Flame, Plasma, None
    public bool SegmentByDodges { get; set; } = false;
    public bool EnableWaves { get; set; } = true;
    public bool EnableShimmer { get; set; } = true;
    public bool EnableGhostTrail { get; set; } = true;
    public bool EnableGlow { get; set; } = true;
    public bool EnableLowPulse { get; set; } = true;
    public bool ShowDialTicks { get; set; } = false;
    public bool ShowGaugeTip { get; set; } = false;
    public bool EnableFloating { get; set; } = false;
    public bool ShowCalibrationIcon { get; set; } = true;

    // Доджи: Мир vs Бой
    public bool ShowDodgeCount { get; set; } = true;
    public bool ShowDodgeRecharge { get; set; } = true;
    public bool ShowDodgeTimer { get; set; } = true;
    public bool AutoDetectDodgeCost { get; set; } = true;
    public int DodgeCostPeace { get; set; } = 10_000;
    public int DodgeCostCombat { get; set; } = 25_000;
    public double DodgeMinReservePercent { get; set; } = 22.0;

    // Координаты окон
    public double? StaminaLeft { get; set; }
    public double? StaminaTop { get; set; }
    public double? NumbersLeft { get; set; }
    public double? NumbersTop { get; set; }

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
                    if (loaded.ConfigVersion < 14)
                    {
                        loaded.ConfigVersion = 14;
                        if (string.IsNullOrWhiteSpace(loaded.InteriorEffect))
                            loaded.InteriorEffect = loaded.EnableWaves ? "Waves" : "None";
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