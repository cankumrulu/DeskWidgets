using System.Windows.Controls;

namespace DeskWidgets.Core;

/// <summary>
/// Tüm widget'ların türediği temel sınıf. Yeni widget eklemek için:
/// 1) Bu sınıftan türeyen bir UserControl yaz,
/// 2) WidgetRegistry'ye bir satır ekle.
/// </summary>
public class WidgetBase : UserControl
{
    public WidgetConfig Config { get; internal set; } = new();

    /// <summary>Widget ayarlarını değiştirdiğinde tetiklenir; yönetici diske kaydeder.</summary>
    public event EventHandler? SettingsChanged;

    /// <summary>Pencere ekrana geldiğinde çağrılır: zamanlayıcıları burada başlat.</summary>
    public virtual void OnStart() { }

    /// <summary>Widget kapatılırken çağrılır: zamanlayıcıları ve abonelikleri burada bırak.</summary>
    public virtual void OnStop() { }

    /// <summary>Sağ tık menüsüne widget'a özel öğeler ekler.</summary>
    public virtual IEnumerable<MenuItem> GetMenuItems() => Enumerable.Empty<MenuItem>();

    protected string GetSetting(string key, string defaultValue) =>
        Config.Settings.TryGetValue(key, out var value) ? value : defaultValue;

    protected bool GetBool(string key, bool defaultValue) =>
        Config.Settings.TryGetValue(key, out var value) ? value == "true" : defaultValue;

    protected void SetSetting(string key, string value)
    {
        Config.Settings[key] = value;
        SaveSettings();
    }

    protected void SetBool(string key, bool value) => SetSetting(key, value ? "true" : "false");

    protected void SaveSettings() => SettingsChanged?.Invoke(this, EventArgs.Empty);
}
