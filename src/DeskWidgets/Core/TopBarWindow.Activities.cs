using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DeskWidgets.Tools;
using Forms=System.Windows.Forms;

namespace DeskWidgets.Core;

internal static class IslandEvents
{
    internal static readonly (string Key,string Title,string Icon)[] Options=[
        ("power","Şarj bağlantısı","\uE83E"),("output","Ses çıkışı ve kulaklık pili","\uE7F6"),
        ("volume","Ses düzeyi","\uE767"),("mic","Mikrofon","\uE720"),
        ("download","İndirme hızı ve kalan süre","\uE896"),("shelf","Raf aktarımı","\uE8B7"),
        ("copy","Kopyalama onayı","\uE8C8"),("timer","Zamanlayıcı","\uE916"),
        ("song","Şarkı değişimi","\uE8D6"),("notice","DeskWidgets bildirimleri","\uEA8F")];
    internal static event Action<string,string,double?>? Received;
    internal static void Send(string key,string text,double? percent=null)
    {
        if (!FocusMode.Silences(key)) Received?.Invoke(key,text,percent);
    }
    internal static bool Enabled(AppSettings s,string key) => s.IslandActivities && !s.HiddenActivities.Contains(key);
    internal static double Space(double width,double left,double right) =>
        Math.Clamp(width-2*Math.Max(left,right)-18,0,330);
}

public sealed partial class TopBarWindow
{
    private Border? _activity;
    private TextBlock? _playerNote;
    private long _noteUntil;
    private TextBlock _eventIcon=null!, _eventText=null!;
    private Border _eventMeter=null!, _eventTrack=null!;
    private IslandAudio? _audio;
    private long _until, _nextTransfer;
    private string? _eventKey;
    private Forms.PowerLineStatus? _power;
    private bool _checkingShelf, _preferShelf;
    private DownloadJob? _tracked;
    private bool _listening;

    private void SyncEvents()
    {
        var settings=_manager.Settings;
        if (!settings.IslandActivities || _closed)
        {
            if (_listening) IslandEvents.Received-=ShowEvent;
            _listening=false;
            _audio?.Dispose();
            _audio=null;
            _tracked=null;
            _checkingShelf=false;
            _nextTransfer=0;
            _power=null;
            ClearEvent();
            RemoveBubble();
            return;
        }
        if (!_listening) IslandEvents.Received+=ShowEvent;
        _listening=true;
        if (_eventKey!=null && !IslandEvents.Enabled(settings,_eventKey)) ClearEvent();
        if (!IslandEvents.Enabled(settings,"power")) _power=null;
        if (!IslandEvents.Enabled(settings,"shelf")) _checkingShelf=false;
        if (!IslandEvents.Enabled(settings,"download")) _tracked=null;
        bool volume=IslandEvents.Enabled(settings,"volume"), mic=IslandEvents.Enabled(settings,"mic"),
            output=IslandEvents.Enabled(settings,"output");
        int mask=(volume?1:0)|(mic?2:0)|(output?4:0);
        if ((_audio?.Mask??0)==mask) return;
        _audio?.Dispose();
        _audio=mask==0 ? null : new IslandAudio(Dispatcher,ShowEvent,volume,mic,output);
        _audio?.Start();
    }

    private void BuildEvent()
    {
        var content=new Grid { Margin=new Thickness(5,0,5,0) };
        _eventIcon=Glyph("");
        _eventIcon.HorizontalAlignment=HorizontalAlignment.Left;
        _eventIcon.VerticalAlignment=VerticalAlignment.Center;
        _eventText=new TextBlock { Margin=new Thickness(23,0,0,0), FontSize=12,FontWeight=FontWeights.SemiBold,
            TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center };
        _eventMeter=new Border { Height=2,CornerRadius=new CornerRadius(1),HorizontalAlignment=HorizontalAlignment.Stretch,
            RenderTransformOrigin=new Point(0,.5), RenderTransform=new ScaleTransform() };
        _eventMeter.SetResourceReference(Border.BackgroundProperty,"Accent");
        _eventTrack=new Border { Background=ThemeService.Tone("#35A0ACC4"),Child=_eventMeter,
            VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(22,0,2,3) };
        content.Children.Add(_eventIcon);
        content.Children.Add(_eventText);
        content.Children.Add(_eventTrack);
        _activity=Glass.Capsule(content);
        _activity.HorizontalAlignment=HorizontalAlignment.Center;
        _activity.RenderTransformOrigin=new Point(.5,.5);
        _activity.RenderTransform=new ScaleTransform();
        _activity.Cursor=System.Windows.Input.Cursors.Hand;
        _activity.ClipToBounds=true;
        _activity.MouseLeftButtonUp+=(_,e)=>{
            var key=_eventKey;
            ClearEvent();
            if (key=="download") DownloadWindow.Open(_manager);
            else if (key=="song" && _items["media"].IsVisible) TogglePlayer();
            e.Handled=true;
        };
        _activity.MouseRightButtonUp+=(_,e)=>{ ClearEvent(); e.Handled=true; };
        ((Grid)_items["media"].Parent).Children.Add(_activity);
    }

    private double EventSpace()
    {
        var grid=(Grid)_items["media"].Parent;
        return IslandEvents.Space(grid.ActualWidth,((Border)_layoutLeft!.Parent).ActualWidth,
            _rightShell.IsVisible?_rightShell.ActualWidth:0);
    }

    private void ShowEvent(string key,string text,double? percent)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.InvokeAsync(()=>ShowEvent(key,text,percent)); return; }
        if (_closed || !IsVisible || !IslandEvents.Enabled(_manager.Settings,key)) return;
        // Müzik kartı kapsülün üstünü kaplar; bildirim o sırada kartın içinde görünür.
        if (_player?.IsOpen==true)
        {
            if (_playerNote==null) return;
            _playerNote.Text=text;
            _playerNote.Visibility=Visibility.Visible;
            _noteUntil=Environment.TickCount64+3000;
            return;
        }
        if (EventSpace()<96) return;
        if (_activity==null) BuildEvent();
        bool start=_eventKey!=key;
        _eventKey=key;
        _until=Environment.TickCount64+(key=="volume"?1550:3000);
        var card=_activity!;
        card.Width=Math.Min(EventSpace(),key is "volume" or "mic"?175:288);
        card.Visibility=Visibility.Visible;
        _items["media"].Opacity=0;
        _items["media"].IsHitTestVisible=false;
        SyncBubble();
        _eventIcon.Text=IslandEvents.Options.First(o=>o.Key==key).Icon;
        _eventText.Text=text;
        _eventTrack.Visibility=percent.HasValue?Visibility.Visible:Visibility.Collapsed;
        if (percent is double p) ((ScaleTransform)_eventMeter.RenderTransform).ScaleX=Math.Clamp(p/100,0,1);
        if (start && SystemParameters.ClientAreaAnimation)
        {
            var grow=new DoubleAnimation(.82,1,TimeSpan.FromMilliseconds(220))
                { EasingFunction=new CubicEase { EasingMode=EasingMode.EaseOut },FillBehavior=FillBehavior.Stop };
            card.RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty,grow);
            card.BeginAnimation(OpacityProperty,new DoubleAnimation(.25,1,TimeSpan.FromMilliseconds(160)){FillBehavior=FillBehavior.Stop});
        }
    }

    private void ClearEvent()
    {
        if (_eventKey==null) return;
        _eventKey=null;
        _activity!.Visibility=Visibility.Collapsed;
        _eventText.Text="";
        _items["media"].Opacity=1;
        _items["media"].IsHitTestVisible=true;
        SyncBubble();
    }

    private void TickEvents()
    {
        if (!_listening) return;
        long now=Environment.TickCount64;
        if (_playerNote!=null && now>=_noteUntil) _playerNote.Visibility=Visibility.Collapsed;
        if (_eventKey!=null)
        {
            double space=EventSpace();
            if (now>=_until || space<96) ClearEvent();
            else if (_activity!.Width>space) _activity.Width=space;
        }
        var settings=_manager.Settings;
        if (_ticks%4==0 && IslandEvents.Enabled(settings,"power"))
        {
            var battery=Forms.SystemInformation.PowerStatus;
            var line=battery.PowerLineStatus;
            if (_power is {} previous && previous!=line && line!=Forms.PowerLineStatus.Unknown &&
                !battery.BatteryChargeStatus.HasFlag(Forms.BatteryChargeStatus.NoSystemBattery))
            {
                double level=battery.BatteryLifePercent*100;
                ShowEvent("power",L.T(line==Forms.PowerLineStatus.Online?"Şarja bağlandı":"Pille çalışıyor")+
                    (level is >=0 and <=100?$"  {level:0}%":""),level is >=0 and <=100?level:null);
            }
            _power=line;
        }
        // Müzik açıkken ilerleme etkinlikleri kapsülün yanındaki balonda durur.
        if (TickBubble()) { _tracked=null; _checkingShelf=false; return; }
        if (_eventKey!=null && _eventKey is not ("download" or "shelf")) return;
        bool shelf=IslandEvents.Enabled(settings,"shelf"), downloads=IslandEvents.Enabled(settings,"download");
        var session=shelf?ShelfTransferSession.For(settings):null;
        if (downloads && _tracked is { Finished:true } done)
        {
            _tracked=null;
            ShowEvent("download",L.T(done.Failed?"İndirme başarısız":done.Cancel.IsCancellationRequested?"İndirme iptal edildi":"İndirme tamamlandı"),null);
            _nextTransfer=now+3500;
            return;
        }
        if (!downloads) _tracked=null;
        if (_checkingShelf && session?.Busy!=true)
        {
            _checkingShelf=false;
            if (shelf) ShowEvent("shelf",L.T("Raf aktarımı sona erdi"),null);
            _nextTransfer=now+3500;
            return;
        }
        bool update=(_eventKey=="shelf" && _checkingShelf || _eventKey=="download" && _tracked!=null)
            && _until>now;
        if (!update && now<_nextTransfer) return;
        long deadline=_until;
        DownloadJob? job=null;
        if (downloads)
            foreach (var candidate in Downloader.Jobs)
                if (!candidate.Finished) { job=candidate; break; }
        _tracked=job;
        _checkingShelf=session?.Busy==true;
        if (!update && job!=null && _checkingShelf) _preferShelf=!_preferShelf;
        if (_checkingShelf && session?.Progress is {} progress && (job==null || _preferShelf))
            ShowEvent("shelf",L.T("Raf aktarımı")+$"  {progress.Percent:0}%  ·  {progress.Processed}/{progress.Total}",progress.Percent);
        else if (job!=null)
            ShowEvent("download",job.Percent is >0 and <100 ? job.Status : L.T("İndiriliyor…"),job.Percent);
        else return;
        // Brief progress windows leave the regular player accessible between updates.
        if (update) _until=deadline;
        else _nextTransfer=now+8000;
    }
}
