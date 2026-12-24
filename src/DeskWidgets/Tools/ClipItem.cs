using System.Windows.Media.Imaging;

namespace DeskWidgets.Tools;

public enum ClipKind { Text, Link, Image }

/// <summary>Pano kaydı; yalnızca açık izinle sabitlenenler yerel şifreli dosyaya yazılır.</summary>
public sealed class ClipItem
{
    public ClipKind Kind { get; init; }
    public string Text { get; init; } = "";
    public BitmapSource? Image { get; init; }

    /// <summary>Aynı içeriğin tekrar kopyalanmasını yakalamak için.</summary>
    public string Key { get; init; } = "";
    public string SourceApp { get; init; } = "";

    public bool Pinned { get; set; }
    public DateTime Time { get; set; } = DateTime.Now;

    public string Age
    {
        get
        {
            var span = DateTime.Now - Time;
            if (span.TotalSeconds < 60) return "şimdi";
            if (span.TotalMinutes < 60) return $"{(int)span.TotalMinutes} dk";
            if (span.TotalHours < 24) return $"{(int)span.TotalHours} sa";
            return $"{(int)span.TotalDays} g";
        }
    }

    public static bool IsLink(string text) =>
        !text.Contains(' ') && !text.Contains('\n') && Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri) &&
        uri.Scheme is "http" or "https" or "ftp" or "mailto";
}
