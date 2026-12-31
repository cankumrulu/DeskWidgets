using System.Windows;

namespace DeskWidgets.Tools;

public sealed class ClipboardPreferences
{
    public bool PersistPinned { get; set; }
    public int MaxTextItems { get; set; } = 30;
    public int MaxImages { get; set; } = 5;
    public int MaxPins { get; set; } = 20;
    public int RetentionMinutes { get; set; }
    public bool CaptureText { get; set; } = true;
    public bool CaptureLinks { get; set; } = true;
    public bool CaptureImages { get; set; } = true;
    public bool IgnoreUnknownSource { get; set; }
    public List<string> ExcludedApps { get; set; } = new();

    internal ClipboardPreferences Copy() => new() { PersistPinned = PersistPinned, MaxTextItems = MaxTextItems,
        MaxImages = MaxImages, MaxPins = MaxPins, RetentionMinutes = RetentionMinutes, CaptureText = CaptureText,
        CaptureLinks = CaptureLinks, CaptureImages = CaptureImages, IgnoreUnknownSource = IgnoreUnknownSource,
        ExcludedApps = ExcludedApps.ToList() };
    internal void Validate()
    {
        if (MaxTextItems is < 1 or > 100 || MaxImages is < 0 or > 10 || MaxPins is < 1 or > 50 || RetentionMinutes is < 0 or > 10080 ||
            ExcludedApps is null || ExcludedApps.Count > 50 || ExcludedApps.Any(app => !ValidApp(app)))
            throw new InvalidDataException(L.T("Pano sınırları veya hariç tutulan uygulamalar geçersiz."));
    }
    internal static bool ValidApp(string? name) => name is { Length: > 0 and <= 100 } &&
        name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && !name.Any(char.IsControl) && AppKey(name) is not ("" or "." or "..");
    internal static string AppKey(string name) => (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name).Trim();
    internal bool Allows(ClipKind kind, string source) =>
        (kind switch { ClipKind.Text => CaptureText, ClipKind.Link => CaptureLinks, ClipKind.Image => CaptureImages && MaxImages > 0, _ => false }) &&
        (!IgnoreUnknownSource || source.Length > 0) && !ExcludedApps.Any(app => AppKey(app).Equals(AppKey(source), StringComparison.OrdinalIgnoreCase));
}

internal static class ClipboardPrivacy
{
    internal static bool IsPrivate(IDataObject data)
    {
        if (data.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing", false) || data.GetDataPresent("Clipboard Viewer Ignore", false)) return true;
        if (!data.GetDataPresent("CanIncludeInClipboardHistory", false)) return false;
        var flag = data.GetData("CanIncludeInClipboardHistory", false);
        return flag switch
        {
            MemoryStream stream when stream.Length >= 4 => ReadFlag(stream) == 0,
            byte[] bytes when bytes.Length >= 4 => System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(bytes) == 0,
            int value => value == 0, uint value => value == 0, bool value => !value, _ => true
        };
    }
    private static int ReadFlag(MemoryStream stream)
    {
        long position = stream.Position;
        try { stream.Position = 0; Span<byte> flag = stackalloc byte[4]; stream.ReadExactly(flag); return System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(flag); }
        finally { stream.Position = position; }
    }
}
