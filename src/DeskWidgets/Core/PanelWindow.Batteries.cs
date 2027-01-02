using System.Windows;
using System.Windows.Controls;
using DeskWidgets.Tools;

namespace DeskWidgets.Core;

public sealed partial class PanelWindow
{
    private void OpenBatteries()
    {
        var settings=_manager.Settings;
        var list=new StackPanel { Margin=new Thickness(16) };
        var window=new Window { Title=L.T("Cihazlar ve pil"), Owner=this, Width=580, Height=490,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Content=new ScrollViewer { Content=list, VerticalScrollBarVisibility=ScrollBarVisibility.Auto } };
        window.SetResourceReference(BackgroundProperty,"PopupBackground");
        window.SetResourceReference(ForegroundProperty,"TextPrimary");
        var status=Text("",12,true);
        var rows=new StackPanel();
        var report=new TextBox { IsReadOnly=true,Visibility=Visibility.Collapsed, TextWrapping=TextWrapping.Wrap,
            Padding=new Thickness(10),FontSize=12,FontFamily=new System.Windows.Media.FontFamily("Consolas") };
        bool busy=false;
        async void Scan()
        {
            if (busy) return;
            busy=true;
            status.Text=L.T("Taranıyor…");
            try
            {
                var devices=await PeripheralPower.Read(true);
                if (settings.EarbudScan) devices.AddRange(await PeripheralPower.Earbuds(true));
                if (!window.IsVisible) return;
                rows.Children.Clear();
                status.Text=devices.Count==0?L.T("Pil bilgisi bulunamadı."):DateTime.Now.ToShortTimeString();
                foreach (var d in devices)
                {
                    string Name()=>settings.PeripheralNames.GetValueOrDefault(d.Key,d.Name);
                    var row=Option(Name()+"    "+d.Label,PeripheralPower.Details(d),!settings.HiddenPeripherals.Contains(d.Key),on=>{
                        settings.HiddenPeripherals.Remove(d.Key);
                        if (!on) settings.HiddenPeripherals.Add(d.Key);
                        if (!on && settings.PeripheralPin==d.Key) settings.PeripheralPin="";
                        _manager.SetBarOrder(settings.BarOrder);
                    });
                    rows.Children.Add(row);
                    var levels=new ComboBox { ItemsSource=new[]{0,5,10,15,20,25,30,40,50},
                        SelectedItem=settings.PeripheralLow.GetValueOrDefault(d.Key,15),Width=65,Margin=new Thickness(5) };
                    levels.SelectionChanged+=(_,_)=>{
                        if (levels.SelectedItem is int n) { settings.PeripheralLow[d.Key]=n; _manager.Save(); }
                    };
                    rows.Children.Add(Wrap(Button(L.T("Adı değiştir"),()=>{
                        var name=InputDialog.Show(window,L.T("Adı değiştir"),d.Name,Name())?.Trim();
                        if (name==null) return;
                        if (name.Length==0) settings.PeripheralNames.Remove(d.Key);
                        else settings.PeripheralNames[d.Key]=name[..Math.Min(60,name.Length)];
                        _manager.Save();
                        Scan();
                    }),Button(L.T("Üst çubuk"),()=>{
                        settings.PeripheralPin=settings.PeripheralPin==d.Key?"":d.Key;
                        settings.HiddenPeripherals.Remove(d.Key);
                        _manager.SetBarOrder(settings.BarOrder);
                        Scan();
                    },settings.PeripheralPin==d.Key),Text(L.T("Uyarı yüzdesi (0 kapalı)"),12),levels));
                }
                foreach (var (last,when) in PeripheralPower.Missing(devices))
                {
                    if (settings.HiddenPeripherals.Contains(last.Key)) continue;
                    var label=settings.PeripheralNames.GetValueOrDefault(last.Key,last.Name);
                    rows.Children.Add(Text($"{label}  ·  {L.T("Son görülen")} {when:g}  ·  {last.Label}",12,true));
                }
            }
            catch (Exception ex) { Logger.Error("Pil taraması",ex); status.Text=L.T("Pil bilgisi bulunamadı."); }
            finally { busy=false; }
        }
        async void Report()
        {
            report.Visibility=Visibility.Visible;
            try { report.Text=await HidBattery.Diagnostics(); }
            catch (Exception ex) { Logger.Error("HID",ex); report.Text=L.T("Pil bilgisi bulunamadı."); }
        }
        list.Children.Add(Wrap(Button(L.T("Yeniden tara"),Scan),Button(L.T("HID tanılama raporu"),Report)));
        list.Children.Add(status);
        list.Children.Add(rows);
        list.Children.Add(report);
        window.Loaded+=(_,_)=>Scan();
        window.ShowDialog();
    }
}
