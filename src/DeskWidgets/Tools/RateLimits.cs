using System.Text.Json;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <param name="Percent">0–100; Claude'un kendi hesapladığı kullanım yüzdesi.</param>
/// <param name="Resets">Pencerenin sıfırlanacağı an (yerel saat).</param>
public sealed record LimitWindow(double Percent, DateTime Resets);

public sealed record RateLimitSnapshot(LimitWindow? Session, LimitWindow? Week, DateTime Updated);

/// <summary>
/// Claude'un gerçek limit yüzdeleri. Claude Code, durum satırı komutuna <c>rate_limits.five_hour / seven_day</c>
/// (used_percentage, resets_at) verir; kurulan küçük betik bunu <c>%AppData%\DeskWidgets\claude-limits.json</c> dosyasına yazar.
/// Dosya yalnızca Claude Code çalışırken güncellenir; süresi dolmuş pencere gösterilmez.
/// </summary>
public static class RateLimits
{
    public static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeskWidgets", "claude-limits.json");
    public static string ScriptPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeskWidgets", "claude-status.ps1");

    public static RateLimitSnapshot? Read(DateTime? now = null)
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            return Parse(File.ReadAllText(FilePath), now ?? DateTime.Now, File.GetLastWriteTime(FilePath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Error("Limit dosyası okunamadı", ex);
            return null;
        }
    }

    public static RateLimitSnapshot? Parse(string json, DateTime now, DateTime updated)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("rate_limits", out var limits)) root = limits;
            var session = Window(root, "five_hour", now);
            var week = Window(root, "seven_day", now);
            return session is null && week is null ? null : new RateLimitSnapshot(session, week, updated);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static LimitWindow? Window(JsonElement parent, string name, DateTime now)
    {
        if (!parent.TryGetProperty(name, out var w) || w.ValueKind != JsonValueKind.Object) return null;
        // Durum satırı biçimi: used_percentage + resets_at (Unix saniye). Hesap kullanım adresi: utilization + resets_at (ISO).
        double percent;
        if (w.TryGetProperty("used_percentage", out var used) && used.ValueKind == JsonValueKind.Number) percent = used.GetDouble();
        else if (w.TryGetProperty("utilization", out var util) && util.ValueKind == JsonValueKind.Number) percent = util.GetDouble();
        else return null;
        if (!w.TryGetProperty("resets_at", out var at)) return null;
        DateTime resets;
        if (at.ValueKind == JsonValueKind.Number) resets = DateTimeOffset.FromUnixTimeSeconds(at.GetInt64()).LocalDateTime;
        else if (at.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(at.GetString(), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsed)) resets = parsed.LocalDateTime;
        else return null;
        return resets <= now ? null : new LimitWindow(Math.Clamp(percent, 0, 999), resets);
    }

    /// <summary>Durum satırı betiği: girdiyi okur, limitler varsa dosyaya yazar ve kısa bir satır basar.</summary>
    public const string Script = """
        $raw = [Console]::In.ReadToEnd()
        try { $d = $raw | ConvertFrom-Json } catch { exit 0 }
        $r = $d.rate_limits
        $line = ''
        if ($r) {
            $dir = Join-Path $env:APPDATA 'DeskWidgets'
            New-Item -ItemType Directory -Force -Path $dir | Out-Null
            @{ rate_limits = $r } | ConvertTo-Json -Depth 6 | Set-Content -Path (Join-Path $dir 'claude-limits.json') -Encoding UTF8
            if ($r.five_hour) { $line += ('5s %' + [math]::Round($r.five_hour.used_percentage)) }
            if ($r.seven_day) { $line += (' | hafta %' + [math]::Round($r.seven_day.used_percentage)) }
        }
        Write-Output $line
        """;
}
