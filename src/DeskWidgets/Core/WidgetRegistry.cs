using DeskWidgets.Widgets.ClipboardHistory;
using DeskWidgets.Widgets.Clock;
using DeskWidgets.Widgets.Currency;
using DeskWidgets.Widgets.Launcher;
using DeskWidgets.Widgets.Note;
using DeskWidgets.Widgets.NowPlaying;
using DeskWidgets.Widgets.Robot;
using DeskWidgets.Widgets.SystemMonitor;
using DeskWidgets.Widgets.Timer;
using DeskWidgets.Widgets.Calendar;
using DeskWidgets.Widgets.Todo;
using DeskWidgets.Widgets.Weather;

namespace DeskWidgets.Core;

public sealed record WidgetDescriptor(string Type, string NameText, Func<WidgetBase> Create, string DescriptionText = "", string Icon = "\uE71D")
{
    public string DisplayName => L.T(NameText);
    public string Description => L.T(DescriptionText);
}

/// <summary>Uygulamanın tanıdığı widget türleri. Yeni widget = buraya bir satır.</summary>
public static class WidgetRegistry
{
    public static IReadOnlyList<WidgetDescriptor> All { get; } = new[]
    {
        new WidgetDescriptor("clock", "Saat ve Tarih", () => new ClockWidget(), "Saat, tarih ve gün", "\uE823"),
        new WidgetDescriptor("weather", "Hava Durumu", () => new WeatherWidget(), "Anlık hava ve 3 günlük tahmin", "\uE753"),
        new WidgetDescriptor("nowplaying", "Şu An Çalan", () => new NowPlayingWidget(), "Çalan şarkı, sarma, ses ve şarkı sözleri", "\uE8D6"),
        new WidgetDescriptor("system", "CPU / RAM", () => new SystemWidget(), "İşlemci ve bellek kullanımı", "\uE950"),
        new WidgetDescriptor("calendar", "Takvim", () => new CalendarWidget(), "Bu hafta ve yaklaşan etkinlikler", "\uE787"),
        new WidgetDescriptor("todo", "Yapılacaklar", () => new TodoWidget(), "İşaretlenebilir görev listesi", "\uE73A"),
        new WidgetDescriptor("note", "Not", () => new NoteWidget(), "Kendiliğinden kaydedilen not kâğıdı", "\uE70B"),
        new WidgetDescriptor("timer", "Zamanlayıcı", () => new TimerWidget(), "Pomodoro, geri sayım ve kronometre", "\uE916"),
        new WidgetDescriptor("launcher", "Hızlı Başlat", () => new LauncherWidget(), "Program, klasör ve siteleri tek tıkla aç", "\uE71D"),
        new WidgetDescriptor("clipboard", "Pano Geçmişi", () => new ClipboardWidget(), "Ortak pano geçmişi; varsayılan bellekte, kalıcı sabitleme isteğe bağlı", "\uE77F"),
        new WidgetDescriptor("currency", "Döviz", () => new CurrencyWidget(), "Dolar, euro, sterlin ve TL çevirici", "\uE8C7"),
        new WidgetDescriptor("robot", "Temizlik Robotu", () => new RobotWidget(), "Masaüstündeki dosyaları klasörlere toplar, silmez", "\uE894"),
    };

    public static WidgetDescriptor? Find(string type) => All.FirstOrDefault(d => d.Type == type);
}
