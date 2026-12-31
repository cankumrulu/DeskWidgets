using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <summary>
/// Claude Code'un durum satırına küçük bir betik bağlar; betik gerçek limit yüzdelerini DeskWidgets'e iletir.
/// Yalnızca kullanıcı isteyince çalışır; ~/.claude/settings.json'ın yedeğini alır, başka bir durum satırı varsa dokunmaz.
/// </summary>
public static class StatusLineSetup
{
    private static string SettingsPath => Path.Combine(
        Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } dir ? dir : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude"),
        "settings.json");

    public static string Command => $"powershell -NoProfile -ExecutionPolicy Bypass -File \"{RateLimits.ScriptPath.Replace('\\', '/')}\"";

    /// <summary>Başarılıysa null, değilse kullanıcıya gösterilecek açıklama.</summary>
    public static string? Install(bool quiet = false)
    {
        string? error = Apply();
        if (!quiet)
        {
            if (error is null) ToastWindow.Show(L.T("Bağlandı"), L.T("Claude Code bir sonraki cevabında limit yüzdelerini göndermeye başlar."));
            else ToastWindow.Show(L.T("Bağlanamadı"), error);
        }
        return error;
    }

    private static string? Apply()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(RateLimits.ScriptPath)!);
            File.WriteAllText(RateLimits.ScriptPath, RateLimits.Script.Replace("\r\n", "\n").Replace("\n", "\r\n"), new UTF8Encoding(true));

            JsonObject root = new();
            if (File.Exists(SettingsPath))
            {
                var text = File.ReadAllText(SettingsPath);
                root = text.Trim().Length == 0 ? new JsonObject() : JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) as JsonObject ?? throw new JsonException("settings.json bir nesne değil");
            }

            if (root["statusLine"] is JsonObject existing)
            {
                var current = existing["command"]?.GetValue<string>() ?? "";
                if (current.Contains("claude-status.ps1", StringComparison.OrdinalIgnoreCase)) return null; // Zaten bağlı.
                return "Claude Code'da zaten başka bir durum satırı var; üzerine yazmadım.";
            }

            if (File.Exists(SettingsPath)) File.Copy(SettingsPath, SettingsPath + ".deskwidgets-yedek", overwrite: true);
            root["statusLine"] = new JsonObject { ["type"] = "command", ["command"] = Command };
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n", new UTF8Encoding(false));
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            Logger.Error("Durum satırı kurulamadı", ex);
            return "Ayar dosyası değiştirilemedi: " + ex.Message;
        }
    }
}
