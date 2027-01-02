using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <summary>Ortak pano geçmişi. Varsayılan bellekte; açık izinle yalnızca sabitler Windows DPAPI ile korunur.</summary>
public sealed class ClipboardHistoryService : IDisposable
{
    private const int WmClipboardUpdate = 0x031D, MaxLength = 20_000;
    private const long MaxPixels = 6_000_000;
    private readonly Func<bool> _enabled;
    private readonly AppSettings _settings;
    private readonly Action _save;
    private readonly ClipboardPinStore? _store;
    private readonly Func<DateTime> _now;
    private readonly List<ClipItem> _items = new();
    private readonly HwndSource? _listener;
    private readonly DispatcherTimer _expiry = new() { Interval = TimeSpan.FromMinutes(1) };
    private readonly CancellationTokenSource _stop = new();
    private bool _disposed, _loadFailed;
    public event Action? Changed;
    public string? Problem { get; private set; }
    public ClipboardPreferences Options => _settings.ClipboardOptions.Copy();
    public bool Enabled => _enabled();
    public string Status => Problem is not null ? (!Enabled ? L.T("Pano kaydı duraklatıldı. ") : "") + L.T(Problem) :
        !Enabled ? L.T("Pano kaydı duraklatıldı.") : _settings.ClipboardOptions.PersistPinned ? L.T("Yalnızca sabitler şifreli olarak saklanıyor.") : L.T("Yalnızca bu oturumda · diske yazılmaz.");

    public ClipboardHistoryService(AppSettings settings, Action save)
        : this(settings, save, new ClipboardPinStore(SettingsStore.Folder), true, null, null) { }
    // Tur ve salt bellek kullanan eski çağrılar dosyaya dokunmaz.
    public ClipboardHistoryService(Func<bool> enabled)
        : this(new AppSettings(), () => { }, null, true, enabled, null) { }
    internal ClipboardHistoryService(AppSettings settings, string folder, Func<DateTime>? now = null)
        : this(settings, () => { }, new ClipboardPinStore(folder), false, null, now) { }
    private ClipboardHistoryService(AppSettings settings, Action save, ClipboardPinStore? store, bool listen, Func<bool>? enabled, Func<DateTime>? now)
    {
        _settings = settings; _save = save; _store = store; _now = now ?? (() => DateTime.Now); _enabled = enabled ?? (() => settings.ClipboardHistory);
        try { settings.ClipboardOptions.Validate(); }
        catch (Exception ex) when (ex is InvalidDataException or NullReferenceException)
        { settings.ClipboardOptions = new(); Problem = "Geçersiz pano tercihleri güvenli varsayılanlara döndürüldü."; }
        _expiry.Tick += (_, _) => Prune();
        if (store is not null)
        {
            try
            {
                if (settings.ClipboardOptions.PersistPinned)
                {
                    _items.AddRange(store.Load());
                    if (_items.Count > settings.ClipboardOptions.MaxPins || _items.Count(item => item.Kind == ClipKind.Image) > 5) throw new InvalidDataException();
                    var kept = _items.Where(item => settings.ClipboardOptions.Allows(item.Kind, item.SourceApp)).ToList();
                    if (kept.Count != _items.Count) { store.Save(kept); _items.Clear(); _items.AddRange(kept); }
                }
                else store.Delete();
            }
            catch (Exception ex) when (IsStoreError(ex)) { _items.Clear(); _loadFailed = true; Problem = "Kalıcı sabitler okunamadı; dosya korunuyor. Yeniden dene veya pano ayarlarından kalıcı kayıtları temizle."; }
        }
        if (listen)
        {
            _listener = new HwndSource(new HwndSourceParameters("DeskWidgets.ClipboardHistory") { ParentWindow = new IntPtr(-3) });
            _listener.AddHook(Hook);
            if (!AddClipboardFormatListener(_listener.Handle)) Problem = "Pano geçmişi dinlenemiyor.";
        }
        UpdateExpiry();
    }
    public IReadOnlyList<ClipItem> Items => _items.OrderByDescending(item => item.Pinned).ToArray();
    public void SetEnabled(bool enabled) { _settings.ClipboardHistory = enabled; _save(); Changed?.Invoke(); }
    public void Clear() { _items.RemoveAll(item => !item.Pinned); UpdateExpiry(); Changed?.Invoke(); }
    public void Remove(ClipItem item)
    {
        var next = _items.Where(current => !ReferenceEquals(item, current)).ToList();
        if (item.Pinned && !Persist(next, _settings.ClipboardOptions)) { Changed?.Invoke(); return; }
        _items.Remove(item); if (!_loadFailed) Problem = null; UpdateExpiry(); Changed?.Invoke();
    }
    public bool TogglePin(ClipItem item)
    {
        if (!_items.Contains(item)) return false;
        if (!item.Pinned && (_items.Count(current => current.Pinned) >= Options.MaxPins || item.Kind == ClipKind.Image && _items.Count(current => current.Pinned && current.Kind == ClipKind.Image) >= 5))
        { Problem = "Sabitleme sınırına ulaşıldı. En fazla seçtiğin sayıda kayıt ve 5 resim sabitlenebilir."; Changed?.Invoke(); return false; }
        item.Pinned = !item.Pinned;
        if (!Persist(_items, _settings.ClipboardOptions)) { item.Pinned = !item.Pinned; Changed?.Invoke(); return false; }
        Problem = null; Prune(); Changed?.Invoke(); return true;
    }
    public bool ApplyOptions(ClipboardPreferences options)
    {
        try { options.Validate(); }
        catch (InvalidDataException) { Problem = "Pano sınırları veya uygulama adları geçersiz."; Changed?.Invoke(); return false; }
        var next = _items.Where(item => options.Allows(item.Kind, item.SourceApp)).ToList();
        if (next.Count(item => item.Pinned) > options.MaxPins)
        { Problem = "Bu sınırı uygulamadan önce birkaç kaydın sabitlemesini kaldır."; Changed?.Invoke(); return false; }
        Trim(next, options, _now());
        if (!Persist(next, options)) { Changed?.Invoke(); return false; }
        _settings.ClipboardOptions = options.Copy(); _items.Clear(); _items.AddRange(next); _save(); Problem = null; _loadFailed = false;
        UpdateExpiry(); Changed?.Invoke(); return true;
    }
    public bool DeleteAll()
    {
        try { _store?.Delete(); }
        catch (Exception ex) when (IsStoreError(ex)) { Problem = "Kalıcı pano dosyası silinemedi. Konuma erişimi kontrol et."; Changed?.Invoke(); return false; }
        _items.Clear(); _loadFailed = false; Problem = null; UpdateExpiry(); Changed?.Invoke(); return true;
    }
    private bool Persist(IReadOnlyList<ClipItem> items, ClipboardPreferences options)
    {
        try
        {
            if (_store is null)
            {
                if (options.PersistPinned) { Problem = "Bu örnek/bellek geçmişinde kalıcı kayıt kullanılamaz."; return false; }
                return true;
            }
            if (options.PersistPinned)
            {
                if (_loadFailed) throw new InvalidDataException();
                _store.Save(items);
            }
            else { _store.Delete(); _loadFailed = false; }
            return true;
        }
        catch (Exception ex) when (IsStoreError(ex))
        { Problem = _loadFailed ? "Önce okunamayan kalıcı kayıtları temizle veya kalıcı sabitlemeyi kapat; eski dosyanın üzerine yazılmadı." : "Kalıcı pano kaydedilemedi; işlem uygulanmadı. Resim başına 2 MB ve toplam 12 MB sınırını veya klasör erişimini kontrol et."; return false; }
    }
    internal bool Add(ClipItem item)
    {
        if (_disposed || !Enabled || !_settings.ClipboardOptions.Allows(item.Kind, item.SourceApp)) return false;
        if (item.Kind is ClipKind.Text or ClipKind.Link && (string.IsNullOrWhiteSpace(item.Text) || item.Text.Length > MaxLength)) return false;
        if (item.Kind == ClipKind.Image && (item.Image is null || (long)item.Image.PixelWidth * item.Image.PixelHeight > MaxPixels)) return false;
        var same = _items.FirstOrDefault(current => current.Key == item.Key);
        if (same is not null)
        {
            // Aynı sabit nesnesi korunur: UI ve kalıcı dosya kimliği değişmez.
            same.Time = item.Time; _items.Remove(same); _items.Insert(0, same);
        }
        else { item.Pinned = false; _items.Insert(0, item); }
        Trim(_items, _settings.ClipboardOptions, _now()); UpdateExpiry(); Changed?.Invoke(); return true;
    }
    internal void Prune()
    {
        int count = _items.Count; Trim(_items, _settings.ClipboardOptions, _now()); UpdateExpiry(); if (count != _items.Count) Changed?.Invoke();
    }
    private static void Trim(List<ClipItem> items, ClipboardPreferences options, DateTime now)
    {
        if (options.RetentionMinutes > 0) items.RemoveAll(item => !item.Pinned && now - item.Time >= TimeSpan.FromMinutes(options.RetentionMinutes));
        foreach (var extra in items.Where(item => !item.Pinned && item.Kind != ClipKind.Image).Skip(options.MaxTextItems).Concat(items.Where(item => !item.Pinned && item.Kind == ClipKind.Image).Skip(options.MaxImages)).ToArray()) items.Remove(extra);
    }
    private void UpdateExpiry()
    {
        if (!_disposed && _settings.ClipboardOptions.RetentionMinutes > 0 && _items.Any(item => !item.Pinned)) _expiry.Start(); else _expiry.Stop();
    }
    private IntPtr Hook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WmClipboardUpdate && !_disposed && Enabled)
        {
            var options = _settings.ClipboardOptions;
            if (!options.CaptureText && !options.CaptureLinks && (!options.CaptureImages || options.MaxImages == 0)) return IntPtr.Zero;
            uint sequence = GetClipboardSequenceNumber(); string source = SourceApplication();
            if (SourceAllowed(source))
                _listener!.Dispatcher.InvokeAsync(() => ReadAsync(sequence, source));
        }
        return IntPtr.Zero;
    }
    private async Task ReadAsync(uint sequence, string source)
    {
        for (int attempt = 0; attempt < 4 && !_disposed; attempt++)
        {
            if (!Enabled || !SourceAllowed(source) || sequence != GetClipboardSequenceNumber()) return;
            try
            {
                var data = Clipboard.GetDataObject(); if (data is null || ClipboardPrivacy.IsPrivate(data)) return;
                ClipItem? item = null;
                if (data.GetData(DataFormats.UnicodeText) is string text)
                    item = new ClipItem { Kind = ClipItem.IsLink(text) ? ClipKind.Link : ClipKind.Text, Text = text, Key = "t:" + text, SourceApp = source, Time = _now() };
                else if (_settings.ClipboardOptions.Allows(ClipKind.Image, source) && data.GetDataPresent(DataFormats.Bitmap) && Clipboard.GetImage() is { } image)
                {
                    if ((long)image.PixelWidth * image.PixelHeight > MaxPixels) return;
                    image.Freeze(); item = new ClipItem { Kind = ClipKind.Image, Image = image, Key = "i:" + Fingerprint(image), SourceApp = source, Time = _now() };
                }
                if (item is not null && sequence == GetClipboardSequenceNumber() && Add(item))
                    IslandEvents.Send("copy", Preview(item) is { Length: > 0 } preview ? L.T("Kopyalandı") + "  ·  " + preview : L.T("Kopyalandı"));
                return;
            }
            catch (ExternalException)
            { try { await Task.Delay(60, _stop.Token); } catch (OperationCanceledException) { return; } }
        }
    }
    /// <summary>Kopyalanan yazının tek satırlık kısa başlangıcı; resimlerde boş.</summary>
    internal static string Preview(ClipItem item)
    {
        if (item.Kind == ClipKind.Image) return "";
        var line = string.Join(" ", item.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return line.Length <= 32 ? line : line[..31] + "…";
    }

    private static string SourceApplication()
    {
        var owner = GetClipboardOwner(); if (owner == IntPtr.Zero) return "";
        GetWindowThreadProcessId(owner, out uint id);
        if (id == 0) return "";
        try { using var process = Process.GetProcessById((int)id); string name = process.ProcessName; return ClipboardPreferences.ValidApp(name) ? name : ""; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception) { return ""; }
    }
    private bool SourceAllowed(string source) => (!_settings.ClipboardOptions.IgnoreUnknownSource || source.Length > 0) &&
        !_settings.ClipboardOptions.ExcludedApps.Any(app => ClipboardPreferences.AppKey(app).Equals(ClipboardPreferences.AppKey(source), StringComparison.OrdinalIgnoreCase));
    internal static string Fingerprint(BitmapSource image)
    {
        var hash = new HashCode(); hash.Add(image.PixelWidth); hash.Add(image.PixelHeight);
        var row = new byte[image.PixelWidth * 4]; var converted = new FormatConvertedBitmap(image, System.Windows.Media.PixelFormats.Bgra32, null, 0);
        for (int i = 0; i < 16; i++) { converted.CopyPixels(new Int32Rect(0, image.PixelHeight * i / 16, image.PixelWidth, 1), row, row.Length, 0); foreach (byte value in row) hash.Add(value); }
        return hash.ToHashCode().ToString("X");
    }
    private static bool IsStoreError(Exception ex) => ex is IOException or UnauthorizedAccessException or InvalidDataException or Win32Exception or System.Text.Json.JsonException or NotSupportedException or ArgumentException or InvalidOperationException or OverflowException or FormatException;
    public void Dispose()
    {
        if (_disposed) return; _disposed = true; _stop.Cancel(); _expiry.Stop();
        if (_listener is not null) { RemoveClipboardFormatListener(_listener.Handle); _listener.RemoveHook(Hook); _listener.Dispose(); }
        _items.Clear();
        _stop.Dispose();
    }
    [DllImport("user32.dll")] private static extern bool AddClipboardFormatListener(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] private static extern IntPtr GetClipboardOwner();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
}
