using System.Windows.Input;
using DeskWidgets.Core;

internal static class ShortcutTests
{
    public static void Run(Action<string, bool, string> verify)
    {
        var settings = new AppSettings();
        int saves = 0;
        Shortcuts.Use(settings, () => saves++);
        try
        {
            verify("Kısayol: ayar yokken varsayılan", Shortcuts.Get(Shortcuts.Command) == "Ctrl+Alt+K" &&
                Shortcuts.Suffix(Shortcuts.Command) == "  (Ctrl+Alt+K)", Shortcuts.Get(Shortcuts.Command));
            verify("Kısayol: varsayılanlar çakışmıyor", Shortcuts.All.Select(s => s.Default).Distinct().Count() == Shortcuts.All.Length, "");

            bool roundTrip = true;
            foreach (var (modifiers, key) in new[] { (ModifierKeys.Control | ModifierKeys.Shift, Key.D7), (ModifierKeys.Windows, Key.J),
                         (ModifierKeys.None, Key.F8), (ModifierKeys.Alt, Key.Space) })
                roundTrip &= Shortcuts.TryParse(Shortcuts.Format(modifiers, key), out var m, out var k) && m == modifiers && k == key;
            verify("Kısayol: yazılan biçim geri okunuyor", roundTrip && !Shortcuts.TryParse("", out _, out _) &&
                !Shortcuts.TryParse("Ctrl+Yok", out _, out _) && !Shortcuts.TryParse("Hyper+K", out _, out _), "");

            verify("Kısayol: tek harf, Shift+harf ve Ctrl+C reddedilir",
                Shortcuts.Validate(ModifierKeys.None, Key.K) is not null && Shortcuts.Validate(ModifierKeys.Shift, Key.K) is not null &&
                Shortcuts.Validate(ModifierKeys.Control, Key.C) is not null && Shortcuts.Validate(ModifierKeys.Alt, Key.F4) is not null, "");
            verify("Kısayol: uygun birleşimler kabul edilir",
                Shortcuts.Validate(ModifierKeys.None, Key.F8) is null && Shortcuts.Validate(ModifierKeys.Control | ModifierKeys.Shift, Key.K) is null &&
                Shortcuts.Validate(ModifierKeys.Windows, Key.J) is null, "");

            var clash = Shortcuts.Set(Shortcuts.Shelf, "Ctrl+Alt+K");
            verify("Kısayol: başka eylemin tuşu alınamaz", clash?.Contains("Komut kutusu") == true &&
                Shortcuts.Get(Shortcuts.Shelf) == "Ctrl+Alt+R" && saves == 0, clash ?? "");

            Shortcuts.Set(Shortcuts.Command, "");
            verify("Kısayol: kapatılan kısayol yazılarda görünmez", Shortcuts.Text(Shortcuts.Command) == "" &&
                Shortcuts.Suffix(Shortcuts.Command) == "" && saves == 1, "");
            Shortcuts.Reset();
            verify("Kısayol: varsayılana dönünce ayarda yer tutmaz", settings.Hotkeys.Count == 0 && Shortcuts.Get(Shortcuts.Command) == "Ctrl+Alt+K", "");
        }
        finally { Shortcuts.Use(new AppSettings(), () => { }); }
    }
}
