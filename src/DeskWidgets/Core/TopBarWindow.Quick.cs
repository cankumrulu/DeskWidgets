using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DeskWidgets.Tools;
using DeskWidgets.Widgets.SystemMonitor;
using Forms = System.Windows.Forms;

namespace DeskWidgets.Core;

public sealed partial class TopBarWindow
{
    private Action? _refreshQuick;
    private double _wheelRest;

    internal static double WheelChange(int delta, bool fine, ref double rest)
    {
        rest += delta / 120d;
        double steps = Math.Truncate(rest);
        rest -= steps;
        return steps * (fine ? .01 : .04);
    }

    internal static string? DroppedAddress(string? text)
    {
        if (text is null || text.Length > 2048) return null;
        var value = text.Trim().TrimEnd('\0');
        if (value.Length is 0 or > 2000 || value.Any(c => char.IsControl(c) || char.IsWhiteSpace(c))
            || !Downloader.IsWebUrl(value) || !Uri.TryCreate(value, UriKind.Absolute, out var address)
            || address.UserInfo.Length != 0 || VideoLinks.IsIncompleteVideoAddress(value)
            || VideoLinks.IsProtected(value)) return null;
        return value;
    }

    private void EnableLinkDrop(Button button)
    {
        button.AllowDrop = true;
        button.ToolTip = L.T("İndirici · Bağlantıyı buraya bırak");
        static string? Read(IDataObject data)
        {
            try
            {
                if (data.GetDataPresent(DataFormats.FileDrop)) return null;
                if (data.GetData(DataFormats.UnicodeText) is string text && DroppedAddress(text) is {} url) return url;
                foreach (string format in new[]{"UniformResourceLocatorW","text/uri-list","UniformResourceLocator"})
                {
                    var raw = data.GetData(format,false);
                    if (raw is MemoryStream stream && stream.Length <= 4096)
                        raw = (format.EndsWith('W') ? System.Text.Encoding.Unicode : System.Text.Encoding.UTF8).GetString(stream.ToArray());
                    if (raw is string link && DroppedAddress(link) is {} valid) return valid;
                }
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or IOException or InvalidOperationException or NotSupportedException) { }
            return null;
        }
        static DragDropEffects Effect(DragDropEffects allowed) =>
            (allowed & DragDropEffects.Copy)!=0 ? DragDropEffects.Copy : allowed & DragDropEffects.Link;
        bool valid=false;
        void Reset() { valid=false; button.Opacity=1; }
        button.DragEnter+=(_,e)=>{
            valid=Read(e.Data)!=null;
            button.Opacity=valid?1:.42;
            e.Effects=valid?Effect(e.AllowedEffects):DragDropEffects.None;
            e.Handled=true;
        };
        button.DragOver+=(_,e)=>{
            e.Effects=valid?Effect(e.AllowedEffects):DragDropEffects.None;
            e.Handled=true;
        };
        button.DragLeave+=(_,_)=>Reset();
        button.Drop+=(_,e)=>{
            Reset();
            e.Handled=true;
            var url=Read(e.Data);
            e.Effects=url==null?DragDropEffects.None:Effect(e.AllowedEffects);
            if (url!=null && e.Effects!=DragDropEffects.None)
                Dispatcher.InvokeAsync(()=>{ if (!_closed) DownloadWindow.Open(_manager,url); });
        };
    }

    internal static string BatteryEstimate(bool plugged,int remaining)
    {
        if (plugged) return L.T("Prize bağlı");
        if (remaining<=0) return L.T("Windows süre tahmini vermiyor");
        return L.T("Tahmini süre")+"  "+ScreenTime.Format(remaining);
    }

    private void QuickActions(Button app, Button download)
    {
        EnableLinkDrop(download);
        app.ToolTip=L.T("Pencere yönetimi · Sol veya sağ tık");
        _battery.ToolTip=L.T("Sol tık: cihazlar ve pil · Sağ tık: denetim merkezi");
        app.PreviewMouseRightButtonUp+=(_,e)=>{ e.Handled=true; ShowWindowMenu(app); };
        _title.MouseRightButtonUp+=(_,e)=>{ e.Handled=true; ShowWindowMenu(_title); };
        _volume.PreviewMouseRightButtonUp+=(_,e)=>{ e.Handled=true; ShowControlCenter(_volume); };
        _battery.Cursor=Cursors.Hand;
        _battery.MouseLeftButtonUp+=(_,e)=>{ e.Handled=true; ShowQuick(_battery,"battery"); };
        _battery.MouseRightButtonUp+=(_,e)=>{ e.Handled=true; ShowControlCenter(_battery); };
        foreach (string key in new[]{"load","screen","control"})
        {
            var target=(Button)((Border)_items[key]).Child;
            target.ToolTip=target.ToolTip+"  ·  "+L.T("Sağ tık: hızlı özet");
            target.PreviewMouseRightButtonUp+=(_,e)=>{ e.Handled=true; ShowQuick(target,key); };
        }
        _volume.ToolTip=L.T("Ses · tıkla: karıştırıcı · orta tık: sustur · Ctrl + tekerlek: %1 · sağ tık: denetim merkezi");
    }

    private void ShowQuick(UIElement anchor,string first)
    {
        if (_openPopup!=null) _openPopup.IsOpen=false;
        var panel=new StackPanel { Width=Math.Clamp(ActualWidth-54,155,318), Margin=new Thickness(6) };
        var card=Popup(anchor,new ScrollViewer { Content=panel, VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            MaxHeight=Math.Max(140, SystemParameters.WorkArea.Height*.72) });
        var updates=new List<Action>();
        void Row(string title,Func<string> read,Action open,UIElement? extra=null)
        {
            var detail=new TextBlock { FontSize=12, Margin=new Thickness(0,3,0,0), TextWrapping=TextWrapping.Wrap,
                MaxWidth=panel.Width-32 };
            detail.SetResourceReference(TextBlock.ForegroundProperty,"TextSecondary");
            var block=new StackPanel { Margin=new Thickness(5,4,5,4) };
            block.Children.Add(new TextBlock { Text=title,FontSize=13,FontWeight=FontWeights.SemiBold });
            block.Children.Add(detail);
            if (extra!=null) block.Children.Add(extra);
            var button=BarButton(block,title,()=>{card.IsOpen=false;open();});
            button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            button.Width=panel.Width-4;
            block.Width=panel.Width-30;
            button.Margin=new Thickness(0,1,0,1);
            panel.Children.Add(button);
            updates.Add(()=>detail.Text=read());
        }
        bool Enabled(string key)=>!_manager.Settings.HiddenBarItems.Contains(key);
        void Section(string key)
        {
            if (!Enabled(key)) return;
            if (key=="load")
                Row(L.T("Sistem özeti"),()=>{
                    var memory=SystemStats.ReadMemory();
                    return _load.Text+"   ·   "+_ram.Text+(memory is {} m ?
                        $"\n{m.Used/1073741824d:0.0} / {m.Total/1073741824d:0.0} GB":"");
                },()=>IslandWindow.Toggle("processes"));
            if (key=="screen" && _manager.Settings.ScreenTimeEnabled)
            {
                var names=new StackPanel { Margin=new Thickness(0,4,0,0) };
                var rows=new List<(DockPanel Box, TextBlock Name, TextBlock Time)>();
                for (int i=0;i<3;i++)
                {
                    var line=new DockPanel { Margin=new Thickness(0,1,0,1) };
                    var time=new TextBlock { FontSize=12,Margin=new Thickness(10,0,0,0),FontWeight=FontWeights.SemiBold };
                    DockPanel.SetDock(time,Dock.Right);
                    var name=new TextBlock { FontSize=12,TextTrimming=TextTrimming.CharacterEllipsis };
                    line.Children.Add(time);
                    line.Children.Add(name);
                    names.Children.Add(line);
                    rows.Add((line,name,time));
                }
                long nextDayRead=0;
                string summary="";
                Row(L.T("Bugünkü etkinlik"),()=>{
                    if (Environment.TickCount64<nextDayRead) return summary;
                    nextDayRead=Environment.TickCount64+10000;
                    var day=ScreenTime.Shared.Day(DateTime.Now);
                    var apps=day.Apps.OrderByDescending(a=>a.Value).Take(3).ToArray();
                    for (int i=0;i<rows.Count;i++)
                    {
                        rows[i].Box.Visibility=i<apps.Length?Visibility.Visible:Visibility.Collapsed;
                        if (i>=apps.Length) continue;
                        rows[i].Name.Text=ProcessView.AppName(apps[i].Key);
                        rows[i].Time.Text=ScreenTime.Format(apps[i].Value);
                    }
                    return summary=ScreenTime.Format(day.Active)+"   ·   "+L.T("Boşta")+" "+ScreenTime.Format(day.Idle);
                },()=>{ProcessView.OpenOnScreenTime=true;IslandWindow.Toggle("processes");},names);
            }
            if (key=="battery" && _battery.Visibility==Visibility.Visible)
                Row(L.T("Pil"),()=>{
                    if (_pinnedBattery is {} device) return device.Label+" · "+PeripheralPower.Details(device);
                    var power=Forms.SystemInformation.PowerStatus;
                    return _battery.Text+"   ·   "+BatteryEstimate(power.PowerLineStatus==Forms.PowerLineStatus.Online,power.BatteryLifeRemaining);
                },()=>Start("ms-settings:batterysaver"));
            if (key is "claude" or "codex")
            {
                bool codex=key=="codex";
                Row(codex?"Codex":"Claude",()=>{
                    var now=DateTime.Now;
                    var limits=codex?UsageService.CodexLimits:UsageService.ClaudeAccountLimits;
                    var lines=new List<string>();
                    void Limit(string name, LimitWindow? window)
                    {
                        if (window!=null && window.Resets>now)
                            lines.Add($"{name}  {window.Percent:0}%  ·  "+UsageDetailsView.Countdown(window.Resets,now));
                    }
                    Limit(L.T("Oturum"),limits?.Session);
                    Limit(L.T("Hafta"),limits?.Week);
                    return lines.Count>0?string.Join("\n",lines):UsageService.ProviderStatus(codex,now).Label;
                },()=>ShowUsageDetails(anchor,codex));
            }
        }
        if (first=="battery")
        {
            panel.Children.Add(ControlCenter.BatteryOverview(_manager,updates,()=>{
                card.IsOpen=false;
                Start("ms-settings:batterysaver");
            }));
        }
        else foreach (var key in new[]{first,"load","screen","battery","claude","codex"}.Distinct()) Section(key);
        panel.Children.Add(BarButton(L.T("Denetim merkezi")+"  →",null,()=>{card.IsOpen=false;ShowControlCenter(anchor);}));
        Action refresh=()=>{foreach (var update in updates) update();};
        _refreshQuick=refresh;
        _refreshQuick();
        card.Closed+=(_,_)=>{ if (_openPopup==card) _openPopup=null; if (_refreshQuick==refresh) _refreshQuick=null; };
        _openPopup=card;
        card.IsOpen=true;
    }
}
