namespace DeskWidgets.Core;

/// <summary>Aramada bulunabilen Windows ayar sayfaları (ms-settings adresleri).</summary>
public static class WindowsSettings
{
    public static readonly (string Name, string Uri, string Words)[] Pages =
    {
        ("Ayarlar", "ms-settings:", "settings"),
        ("Ekran", "ms-settings:display", "parlaklık çözünürlük ölçek display"),
        ("Gece ışığı", "ms-settings:nightlight", "mavi ışık"),
        ("Ses", "ms-settings:sound", "hoparlör mikrofon sound"),
        ("Bildirimler", "ms-settings:notifications", "notification"),
        ("Odaklanma", "ms-settings:quiethours", "rahatsız etmeyin"),
        ("Güç ve pil", "ms-settings:powersleep", "uyku batarya power"),
        ("Depolama", "ms-settings:storagesense", "disk alan temizlik storage"),
        ("Çoklu görev", "ms-settings:multitasking", "snap pencere"),
        ("Pano ayarları", "ms-settings:clipboard", "clipboard"),
        ("Hakkında", "ms-settings:about", "bilgisayar adı sürüm"),
        ("Bluetooth ve cihazlar", "ms-settings:bluetooth", "kulaklık eşleştir"),
        ("Yazıcılar ve tarayıcılar", "ms-settings:printers", "printer"),
        ("Fare", "ms-settings:mousetouchpad", "imleç mouse"),
        ("Dokunmatik yüzey", "ms-settings:devices-touchpad", "touchpad"),
        ("Yazma", "ms-settings:typing", "klavye"),
        ("Wi-Fi", "ms-settings:network-wifi", "kablosuz internet ağ"),
        ("Ağ ve internet", "ms-settings:network", "ethernet bağlantı network"),
        ("VPN", "ms-settings:network-vpn", "vpn"),
        ("Arka plan", "ms-settings:personalization-background", "duvar kağıdı wallpaper"),
        ("Renkler", "ms-settings:colors", "koyu mod tema"),
        ("Temalar", "ms-settings:themes", "tema"),
        ("Kilit ekranı", "ms-settings:lockscreen", "lock"),
        ("Görev çubuğu", "ms-settings:taskbar", "taskbar"),
        ("Yüklü uygulamalar", "ms-settings:appsfeatures", "program kaldır uninstall"),
        ("Varsayılan uygulamalar", "ms-settings:defaultapps", "tarayıcı"),
        ("Başlangıç uygulamaları", "ms-settings:startupapps", "açılış startup"),
        ("Hesap bilgileri", "ms-settings:yourinfo", "kullanıcı profil"),
        ("Oturum açma seçenekleri", "ms-settings:signinoptions", "parola pin şifre"),
        ("Tarih ve saat", "ms-settings:dateandtime", "saat dilimi"),
        ("Dil ve bölge", "ms-settings:regionlanguage", "türkçe klavye language"),
        ("Oyun modu", "ms-settings:gaming-gamemode", "oyun"),
        ("Erişilebilirlik", "ms-settings:easeofaccess", "büyüteç metin boyutu"),
        ("Gizlilik ve güvenlik", "ms-settings:privacy", "izin kamera konum"),
        ("Windows Update", "ms-settings:windowsupdate", "güncelleme update"),
        ("Windows Güvenliği", "windowsdefender:", "virüs defender güvenlik duvarı"),
    };
}
