using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Input;

namespace DeskWidgets.Core;

public sealed record ShortcutInfo(string Id, string NameText, string Default)
{
    public string Name => L.T(NameText);
}

/// <summary>
/// Kullanıcının değiştirebildiği genel kısayollar. Ayarlarda yalnızca varsayılandan farklı olanlar tutulur;
/// boş değer "bu kısayol kapalı" demektir. Saklanan biçim "Ctrl+Alt+K" gibidir.
/// </summary>
public static class Shortcuts
{
    public const string Command = "command", Start = "start", Panel = "panel", Clipboard = "clipboard",
        Shelf = "shelf", Capture = "capture", Ocr = "ocr", Pin = "pin", Hide = "hide",
        Left = "win-left", Right = "win-right", Max = "win-max", Center = "win-center", TopLeft = "win-top-left",
        TopRight = "win-top-right", BottomLeft = "win-bottom-left", BottomRight = "win-bottom-right", NextScreen = "win-next-screen",
        Focus = "focus", Cinema = "cinema", Phone = "phone";

    // Ctrl+Alt Türkçe klavyede AltGr demek: varsayılanlarda AltGr'li karakteri olmayan harfler seçildi.
    public static readonly ShortcutInfo[] All =
    {
        new(Command, "Komut kutusu", "Ctrl+Alt+K"),
        new(Start, "Başlat paneli", "Ctrl+Alt+B"),
        new(Panel, "Üst panel", "Ctrl+Alt+P"),
        new(Clipboard, "Pano geçmişi", "Ctrl+Alt+V"),
        new(Shelf, "Dosya rafı", "Ctrl+Alt+R"),
        new(Capture, "Ekran görüntüsü", "Ctrl+Alt+X"),
        new(Ocr, "Ekrandaki yazıyı kopyala", "Ctrl+Alt+O"),
        new(Pin, "Öndeki pencereyi üstte sabitle", "Ctrl+Alt+U"),
        new(Hide, "Widget'ları gizle / göster", "Ctrl+Alt+W"),
        new(Focus, "Odak modu", "Ctrl+Alt+F"),
        new(Cinema, "Sinematik masaüstü", "Ctrl+Alt+H"),
        new(Phone, "Telefona gönder (QR)", "Ctrl+Alt+G"),
        new(Left, "Pencere: sol yarı", "Ctrl+Alt+Left"),
        new(Right, "Pencere: sağ yarı", "Ctrl+Alt+Right"),
        new(Max, "Pencere: ekranı kapla", "Ctrl+Alt+Up"),
        new(Center, "Pencere: ortala", "Ctrl+Alt+Down"),
        new(TopLeft, "Pencere: sol üst köşe", "Ctrl+Alt+Home"),
        new(TopRight, "Pencere: sağ üst köşe", "Ctrl+Alt+PageUp"),
        new(BottomLeft, "Pencere: sol alt köşe", "Ctrl+Alt+End"),
        new(BottomRight, "Pencere: sağ alt köşe", "Ctrl+Alt+PageDown"),
        new(NextScreen, "Pencere: sonraki ekrana taşı", "Ctrl+Alt+N"),
    };

    private static AppSettings _settings = new();
    private static Action _save = () => { };
    private static readonly Dictionary<string, Action> Actions = new();
    private static readonly Dictionary<string, HotkeyService> Active = new();
    private static readonly HashSet<string> Failed = new();
    private static bool _suspended;

    /// <summary>Bir kısayol değiştiğinde menü ve ipuçları yenilenir.</summary>
    public static event Action? Changed;

    public static void Use(AppSettings settings, Action save)
    {
        _settings = settings;
        _save = save;
    }

    public static string Get(string id) =>
        _settings.Hotkeys.TryGetValue(id, out var chord) ? chord : All.First(s => s.Id == id).Default;

    /// <summary>Ekranda gösterilecek biçim; kısayol kapalıysa boş.</summary>
    public static string Text(string id) => Display(Get(id));

    /// <summary>Menü yazısının sonuna eklenir: "  (Ctrl+Alt+K)".</summary>
    public static string Suffix(string id) => Text(id) is { Length: > 0 } text ? $"  ({text})" : "";

    /// <summary>Cümle içine eklenir: " (Ctrl+Alt+K)".</summary>
    public static string Inline(string id) => Text(id) is { Length: > 0 } text ? $" ({text})" : "";

    /// <summary>Açıklamanın başına eklenir: "Ctrl+Alt+K  ·  ".</summary>
    public static string Lead(string id) => Text(id) is { Length: > 0 } text ? $"{text}  ·  " : "";

    /// <summary>Windows bu kısayolu vermedi (başka uygulama kullanıyor).</summary>
    public static bool IsBlocked(string id) => Failed.Contains(id);

    public static void Bind(string id, Action action) => Actions[id] = action;

    public static void Apply()
    {
        Release();
        Failed.Clear();
        if (_suspended) return;
        foreach (var (id, action) in Actions)
        {
            if (!TryParse(Get(id), out var modifiers, out var key)) continue;
            var hotkey = new HotkeyService((uint)modifiers, (uint)KeyInterop.VirtualKeyFromKey(key), action);
            if (hotkey.Registered) Active[id] = hotkey;
            else
            {
                hotkey.Dispose();
                Failed.Add(id);
                Logger.Error($"{Text(id)} kısayolu alınamadı; başka bir uygulama kullanıyor olabilir");
            }
        }
    }

    /// <summary>Yeni kısayol tuşlanırken eskileri çalışmasın diye kayıtlar geçici olarak bırakılır.</summary>
    public static void Suspend(bool suspended)
    {
        if (_suspended == suspended) return;
        _suspended = suspended;
        Apply();
    }

    public static void Shutdown()
    {
        Release();
        Actions.Clear();
    }

    private static void Release()
    {
        foreach (var hotkey in Active.Values) hotkey.Dispose();
        Active.Clear();
    }

    /// <summary>Kısayolu değiştirir ("" kapatır). Değiştirilemezse nedenini döndürür.</summary>
    public static string? Set(string id, string chord)
    {
        if (chord != Get(id) && chord.Length > 0)
        {
            if (Owner(chord, id) is { } other) return $"{Display(chord)} zaten “{other.Name}” için kullanılıyor.";
            if (!TryParse(chord, out var modifiers, out var key)) return "Bu tuş birleşimi kullanılamıyor.";
            using var trial = new HotkeyService((uint)modifiers, (uint)KeyInterop.VirtualKeyFromKey(key), () => { });
            if (!trial.Registered) return $"{Display(chord)} Windows'ta ya da başka bir uygulamada kullanılıyor.";
        }
        Store(id, chord);
        return null;
    }

    /// <summary>Hepsini varsayılana döndürür.</summary>
    public static void Reset()
    {
        _settings.Hotkeys.Clear();
        Commit();
    }

    private static void Store(string id, string chord)
    {
        if (chord == All.First(s => s.Id == id).Default) _settings.Hotkeys.Remove(id);
        else _settings.Hotkeys[id] = chord;
        Commit();
    }

    private static void Commit()
    {
        _save();
        Apply();
        Changed?.Invoke();
    }

    public static ShortcutInfo? Owner(string chord, string except) =>
        All.FirstOrDefault(s => s.Id != except && Get(s.Id) == chord);

    /// <summary>Basılan tuşlar kısayol olmaya uygun değilse nedenini döndürür.</summary>
    public static string? Validate(ModifierKeys modifiers, Key key)
    {
        bool functionKey = key is >= Key.F1 and <= Key.F24;
        if (!functionKey && (modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == 0)
            return "Ctrl, Alt ya da Windows tuşuyla birlikte kullan (F1–F24 tek başına olabilir).";
        bool everyday =
            (modifiers == ModifierKeys.Control && key is Key.A or Key.C or Key.F or Key.N or Key.O or Key.P or Key.S
                or Key.T or Key.V or Key.W or Key.X or Key.Y or Key.Z or Key.Escape) ||
            (modifiers == ModifierKeys.Alt && key is Key.F4 or Key.Tab or Key.Escape);
        return everyday ? "Bu birleşim Windows'ta ve programlarda sürekli kullanılır." : null;
    }

    public static string Format(ModifierKeys modifiers, Key key)
    {
        var parts = new List<string>();
        if (modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(key is >= Key.D0 and <= Key.D9 ? ((int)key - (int)Key.D0).ToString(CultureInfo.InvariantCulture) : key.ToString());
        return string.Join("+", parts);
    }

    public static bool TryParse(string chord, out ModifierKeys modifiers, out Key key)
    {
        modifiers = ModifierKeys.None;
        key = Key.None;
        var parts = chord.Split('+');
        foreach (var part in parts.SkipLast(1))
        {
            var modifier = part switch
            {
                "Ctrl" => ModifierKeys.Control,
                "Alt" => ModifierKeys.Alt,
                "Shift" => ModifierKeys.Shift,
                "Win" => ModifierKeys.Windows,
                _ => ModifierKeys.None,
            };
            if (modifier == ModifierKeys.None) return false;
            modifiers |= modifier;
        }
        var name = parts[^1];
        if (name.Length == 1 && char.IsAsciiDigit(name[0])) key = Key.D0 + (name[0] - '0');
        else if (name.Length == 0 || char.IsAsciiDigit(name[0]) || !Enum.TryParse(name, out key)) return false;
        return key != Key.None;
    }

    private static string Display(string chord)
    {
        if (!TryParse(chord, out _, out var key)) return "";
        var parts = chord.Split('+');
        var name = parts[^1];
        if (name.StartsWith("Oem", StringComparison.Ordinal))
        {
            // Noktalama tuşları klavye düzenine göre değişir (Türkçe Q'da ş, ö, ç…).
            char c = (char)(MapVirtualKey((uint)KeyInterop.VirtualKeyFromKey(key), 2) & 0xFFFF);
            name = c == '+' ? "Artı" : char.IsControl(c) ? name : char.ToUpper(c, CultureInfo.GetCultureInfo("tr-TR")).ToString();
        }
        else name = key switch
        {
            Key.Return => "Enter",
            Key.Next => "PageDown",
            Key.Prior => "PageUp",
            Key.Snapshot => "PrtSc",
            Key.Left => "←",
            Key.Right => "→",
            Key.Up => "↑",
            Key.Down => "↓",
            Key.Capital => "CapsLock",
            _ => name,
        };
        parts[^1] = name;
        return string.Join("+", parts);
    }

    /// <summary>Ctrl+Alt (AltGr) ile bu tuş klavyede bir karakter yazıyorsa o karakteri döndürür.</summary>
    public static string? TypedCharacter(string chord)
    {
        if (!TryParse(chord, out var modifiers, out var key) ||
            modifiers.HasFlag(ModifierKeys.Windows) || !modifiers.HasFlag(ModifierKeys.Control | ModifierKeys.Alt)) return null;
        uint virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);
        var state = new byte[256];
        state[0x11] = state[0x12] = 0x80;
        if (modifiers.HasFlag(ModifierKeys.Shift)) state[0x10] = 0x80;
        var buffer = new StringBuilder(8);
        // 4: klavyenin ölü tuş durumuna dokunma.
        int count = ToUnicode(virtualKey, MapVirtualKey(virtualKey, 0), state, buffer, buffer.Capacity, 4);
        return count != 0 && buffer.Length > 0 && !char.IsControl(buffer[0]) ? buffer[0].ToString() : null;
    }

    [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint code, uint type);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int ToUnicode(uint key, uint scan, byte[] state, StringBuilder buffer, int size, uint flags);
}
