using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Aion2DpsOverlay;

public record UpdateInfo(
    string Version,
    string Title,
    string ReleaseNotes,
    string HtmlUrl,
    string DownloadUrl);

public static class UpdateChecker
{
    private const string ApiUrl = "https://api.github.com/repos/TanikXD/aion-2-stamina-bar/releases/latest";

    // Текущая версия (с железным фоллбэком на случай single-file сборки)
    public static readonly Version CurrentVersion = new(2, 2, 0);

    public static Version GetCurrentVersion()
    {
        try
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            if (v != null && v > new Version(0, 0, 0)) return Normalize(v);
        }
        catch { }
        return CurrentVersion;
    }

    public static async Task<UpdateInfo?> CheckAsync()
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Aion2StaminaOverlay/2.2");

            string json = await http.GetStringAsync(ApiUrl);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            string tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
            string title = root.TryGetProperty("name", out var n) ? n.GetString() ?? tag : tag;
            string body = root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
            string htmlUrl = root.TryGetProperty("html_url", out var h) ? h.GetString() ?? "" : "";

            string downloadUrl = htmlUrl;
            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    string aName = asset.TryGetProperty("name", out var an) ? an.GetString() ?? "" : "";
                    string aUrl = asset.TryGetProperty("browser_download_url", out var au) ? au.GetString() ?? "" : "";
                    if (!string.IsNullOrEmpty(aUrl) &&
                        (aName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                         aName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)))
                    {
                        downloadUrl = aUrl;
                        break;
                    }
                }
            }

            Version? remoteVer = ExtractVersion(tag) ?? ExtractVersion(title);
            if (remoteVer == null) return null;

            Version currentVer = GetCurrentVersion();
            if (remoteVer > currentVer)
            {
                string verDisplay = $"{remoteVer.Major}.{remoteVer.Minor}" + (remoteVer.Build > 0 ? $".{remoteVer.Build}" : "");
                if (string.IsNullOrWhiteSpace(body)) body = "No changelog provided.";
                return new UpdateInfo(verDisplay, title, body, htmlUrl, downloadUrl);
            }
        }
        catch
        {
            // Офлайн или ошибка сети
        }
        return null;
    }

    private static Version? ExtractVersion(string text)
    {
        // Ищет последнюю версию в строке вида 'v2.2' или 'stamina-aion2-2.1'
        var matches = Regex.Matches(text, @"\b(?:v|ver|version)?\s*(\d+(?:\.\d+){1,3})\b", RegexOptions.IgnoreCase);
        for (int i = matches.Count - 1; i >= 0; i--)
        {
            string val = matches[i].Groups[1].Value;
            if (Version.TryParse(val, out var v)) return Normalize(v);
        }

        var direct = Regex.Match(text, @"\d+(?:\.\d+)+");
        return direct.Success && Version.TryParse(direct.Value, out var dv) ? Normalize(dv) : null;
    }

    private static Version Normalize(Version v) =>
        new(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
}