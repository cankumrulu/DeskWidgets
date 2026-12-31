namespace DeskWidgets.Core;

/// <summary>Aramada bulunabilen Windows ayar sayfaları (ms-settings adresleri).</summary>
public static class WindowsSettings
{
    public static readonly (string Name, string Uri, string Words)[] Pages =
    {
        (L.T("Ayarlar"), "ms-settings:", "settings"),
        (L.T("Ekran"), "ms-settings:display", "parlaklık çözünürlük ölçek display"),
        (L.T("Gece ışığı"), "ms-settings:nightlight", "mavi ışık"),
        (L.T("Ses"), "ms-settings:sound", "hoparlör mikrofon sound"),
        (L.T("Bildirimler"), "ms-settings:notifications", "notification"),
        (L.T("Odaklanma"), "ms-settings:quiethours", "rahatsız etmeyin"),
        (L.T("Güç ve pil"), "ms-settings:powersleep", "uyku batarya power"),
        (L.T("Depolama"), "ms-settings:storagesense", "disk alan temizlik storage"),
        (L.T("Çoklu görev"), "ms-settings:multitasking", "snap pencere"),
        (L.T("Pano ayarları"), "ms-settings:clipboard", "clipboard"),
        (L.T("Hakkında"), "ms-settings:about", "bilgisayar adı sürüm"),
        (L.T("Bluetooth ve cihazlar"), "ms-settings:bluetooth", "kulaklık eşleştir"),
        (L.T("Yazıcılar ve tarayıcılar"), "ms-settings:printers", "printer"),
        (L.T("Fare"), "ms-settings:mousetouchpad", "imleç mouse"),
        (L.T("Dokunmatik yüzey"), "ms-settings:devices-touchpad", "touchpad"),
        (L.T("Yazma"), "ms-settings:typing", "klavye"),
        (L.T("Wi-Fi"), "ms-settings:network-wifi", "kablosuz internet ağ"),
        (L.T("Ağ ve internet"), "ms-settings:network", "ethernet bağlantı network"),
        (L.T("VPN"), "ms-settings:network-vpn", "vpn"),
        (L.T("Arka plan"), "ms-settings:personalization-background", "duvar kağıdı wallpaper"),
        (L.T("Renkler"), "ms-settings:colors", "koyu mod tema"),
        (L.T("Temalar"), "ms-settings:themes", "tema"),
        (L.T("Kilit ekranı"), "ms-settings:lockscreen", "lock"),
        (L.T("Görev çubuğu"), "ms-settings:taskbar", "taskbar"),
        (L.T("Yüklü uygulamalar"), "ms-settings:appsfeatures", "program kaldır uninstall"),
        (L.T("Varsayılan uygulamalar"), "ms-settings:defaultapps", "tarayıcı"),
        (L.T("Başlangıç uygulamaları"), "ms-settings:startupapps", "açılış startup"),
        (L.T("Hesap bilgileri"), "ms-settings:yourinfo", "kullanıcı profil"),
        (L.T("Oturum açma seçenekleri"), "ms-settings:signinoptions", "parola pin şifre"),
        (L.T("Tarih ve saat"), "ms-settings:dateandtime", "saat dilimi"),
        (L.T("Dil ve bölge"), "ms-settings:regionlanguage", "türkçe klavye language"),
        (L.T("Oyun modu"), "ms-settings:gaming-gamemode", "oyun"),
        (L.T("Erişilebilirlik"), "ms-settings:easeofaccess", "büyüteç metin boyutu"),
        (L.T("Gizlilik ve güvenlik"), "ms-settings:privacy", "izin kamera konum"),
        (L.T("Windows Update"), "ms-settings:windowsupdate", "güncelleme update"),
        (L.T("Windows Güvenliği"), "windowsdefender:", "virüs defender güvenlik duvarı"),
    };
}
