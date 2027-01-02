using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DeskWidgets.Core;

public sealed partial class PanelWindow
{
    private const string BarDrag = "DeskWidgets.BarItem";
    internal static void SelectBarProfile(AppSettings settings,string profile)
    {
        if (settings.BarProfile == profile) return;
        if (settings.BarProfile == "") settings.BarCustomHidden = [..settings.HiddenBarItems];
        string[] visible = profile switch
        {
            "minimal" => ["media","volume","clock"],
            "developer" => ["command","tools","download","media","load","claude","codex","clock","volume"],
            "daily" => ["panel","command","download","media","weather","reminder","network","volume","battery","clock"],
            "gaming" => ["media","load","network","volume","battery","clock"],
            _ => []
        };
        settings.HiddenBarItems = visible.Length == 0 ? [..settings.BarCustomHidden] :
            TopBarWindow.Items.Select(item=>item.Key).Except(visible).ToList();
        settings.BarProfile = profile;
    }

    internal static List<string> MoveBarItem(AppSettings settings,string key,string before,bool after)
    {
        var order = TopBarWindow.Groups(settings).SelectMany(group=>group).ToList();
        if (key=="media" || key==before || !order.Contains(before) || !order.Remove(key)) return order;
        order.Insert(order.IndexOf(before)+(after?1:0),key);
        return order;
    }

    private void ActivityEditor()
    {
        var s=_manager.Settings;
        _body.Children.Add(Option("Dynamic Island",L.T("Etkinlikleri kısa süreliğine üst çubuğun ortasında göster."),
            s.IslandActivities,on=>{ s.IslandActivities=on; _manager.SetBarOrder(s.BarOrder); }));
        if (!s.IslandActivities) return;
        var choices=new WrapPanel();
        foreach (var (key,title,_) in IslandEvents.Options)
        {
            var toggle=new CheckBox { Content=L.T(title), IsChecked=!s.HiddenActivities.Contains(key),
                Foreground=ThemeService.Ink, Margin=new Thickness(5,6,14,6), MinWidth=168 };
            toggle.Click+=(_,_)=>{
                s.HiddenActivities.Remove(key);
                if (toggle.IsChecked!=true) s.HiddenActivities.Add(key);
                _manager.SetBarOrder(s.BarOrder);
            };
            choices.Children.Add(toggle);
        }
        _body.Children.Add(Card(choices,new Thickness(0,0,8,12)));
    }

    private void BarEditor()
    {
        var settings = _manager.Settings;
        void Save() => _manager.SetBarOrder(settings.BarOrder);
        Button Profile(string title,string id) => Button(title,()=>{ SelectBarProfile(settings,id); Save(); },settings.BarProfile==id);
        _body.Children.Add(Wrap(Profile(L.T("Minimal"),"minimal"),Profile(L.T("Geliştirici"),"developer"),
            Profile(L.T("Günlük"),"daily"),Profile(L.T("Oyuncu"),"gaming"),Profile(L.T("Özel"),"")));
        _body.Children.Add(Text(L.T("Limit göstergeleri"),13));
        Button Mode(string title,int mode) => Button(title,()=>{ settings.BarUsageMode=mode; Save(); },settings.BarUsageMode==mode);
        _body.Children.Add(Wrap(Mode(L.T("Otomatik"),0),Mode(L.T("Halka"),1),Mode(L.T("Yüzde"),2),Mode(L.T("Ayrıntı"),3)));
        _body.Children.Add(Text(L.T("⠿ ile taşı. Yıldızlı öğeler dar ekranda öncelikli kalır."),12,faded:true));
        var groups=TopBarWindow.Groups(settings).ToArray();
        for (int side=0;side<3;side++)
        {
            bool left=side==0;
            _body.Children.Add(Heading(left?L.T("Sol"):side==1?L.T("Merkez"):L.T("Sağ")));
            foreach (var key in groups[side])
            {
                var (_,name,description)=TopBarWindow.Items.Single(item=>item.Key==key);
                var option=Option(name,description,!settings.HiddenBarItems.Contains(key),on=>_manager.SetBarItem(key,on));
                _body.Children.Add(option);
                if (key=="media" || option.Child is not DockPanel panel) continue;
                bool pinned=settings.BarPinned.Contains(key);
                var star=Button(pinned?"★":"☆",()=>{
                    if (!settings.BarPinned.Remove(key)) settings.BarPinned.Add(key);
                    Save();
                },pinned);
                star.ToolTip=L.T("Sabitle");
                void Move(string target,bool after) => _manager.SetBarOrder(MoveBarItem(settings,key,target,after));
                var swap=Button(left?"→":"←",()=>Move("media",left));
                swap.ToolTip=left?L.T("Sağ"):L.T("Sol");
                var rowKeys=groups[side];
                int index=Array.IndexOf(rowKeys,key);
                var up=Button("↑",()=>Move(rowKeys[index-1],false));
                var down=Button("↓",()=>Move(rowKeys[index+1],true));
                up.IsEnabled=index>0;
                down.IsEnabled=index+1<rowKeys.Length;
                var controls=Wrap(star,swap,up,down);
                DockPanel.SetDock(controls,Dock.Right);
                panel.Children.Insert(1,controls);
                var grip=Text("⠿",21,faded:true);
                grip.Cursor=Cursors.SizeAll;
                grip.Margin=new Thickness(4,0,12,0);
                Point? origin=null;
                grip.MouseLeftButtonDown+=(_,e)=>{ origin=e.GetPosition(grip); grip.CaptureMouse(); };
                grip.MouseLeftButtonUp+=(_,_)=>{ origin=null; grip.ReleaseMouseCapture(); };
                grip.MouseMove+=(_,e)=>{
                    if (e.LeftButton!=MouseButtonState.Pressed) { origin=null; return; }
                    if (origin is not Point p || (e.GetPosition(grip)-p).Length<5) return;
                    origin=null;
                    grip.ReleaseMouseCapture();
                    DragDrop.DoDragDrop(grip,new DataObject(BarDrag,key),DragDropEffects.Move);
                };
                panel.Children.Insert(0,grip);
                option.AllowDrop=true;
                option.DragOver+=(_,e)=>{
                    if (!e.Data.GetDataPresent(BarDrag)) return;
                    option.Opacity=.65;
                    e.Effects=DragDropEffects.Move;
                    e.Handled=true;
                };
                option.DragLeave+=(_,_)=>option.Opacity=1;
                option.Drop+=(_,e)=>{
                    option.Opacity=1;
                    if (e.Data.GetData(BarDrag) is not string source || source==key) return;
                    _manager.SetBarOrder(MoveBarItem(settings,source,key,e.GetPosition(option).Y>option.ActualHeight/2));
                    e.Handled=true;
                };
            }
        }
    }
}
