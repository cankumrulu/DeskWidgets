using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DeskWidgets.Core;
using DeskWidgets.Docking;
using static DeskWidgets.Tools.ImportProject;

namespace DeskWidgets.Tools;

internal sealed class WallpaperImportWindow : Window
{
    private readonly WidgetManager _manager;
    private readonly List<(ImportProject Project,CheckBox Check,TextBlock State)> _rows=[];
    private readonly StackPanel _list=new();
    private readonly TextBlock _status=Text("",13);
    private readonly ProgressBar _bar=new(){Height=6,Maximum=1,Margin=new Thickness(0,8,0,10)};
    private readonly Button _start;
    private readonly Button _cancel;
    private readonly StackPanel _controls=new();
    private readonly ComboBox _quality=Choice([Say("Otomatik","Auto"),"720p","1080p","1440p","2160p"],4);
    private readonly ComboBox _fps=Choice([Say("Oto FPS","Auto FPS"),"30 FPS","60 FPS"],2);
    private readonly ComboBox _duration=Choice(["15 s","30 s","60 s","120 s"],1);
    private readonly CheckBox _fade=new(){IsChecked=true,Content=Say("Yumuşak döngü","Smooth loop"),Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center};
    private CancellationTokenSource? _job;
    private bool _close;
    internal int Imported {get;private set;}

    private static TextBlock Text(string value,double size=12)=>new(){Text=value,FontSize=size,Foreground=Brushes.White,
        TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
    private static ComboBox Choice(string[] values,int index)=>new(){ItemsSource=values,SelectedIndex=index,
        Width=100,Margin=new Thickness(0,0,10,0),Padding=new Thickness(7,5,7,5)};
    private static Button ActionButton(string title,Action click)
    {
        var b=DownloadWindow.Flat(title,click);
        b.Foreground=Brushes.White;
        b.Background=ThemeService.Tone("#FF30313A");
        b.Margin=new Thickness(0,0,8,0);
        return b;
    }

    internal WallpaperImportWindow(Window owner,WidgetManager manager)
    {
        Owner=owner;
        _manager=manager;
        Title=Say("Wallpaper Engine’den içe aktar","Import from Wallpaper Engine");
        Background=ThemeService.Tone("#FF191A21");
        Width=690; Height=710;
        MaxHeight=SystemParameters.WorkArea.Height;
        MaxWidth=SystemParameters.WorkArea.Width;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var layout=new DockPanel {Margin=new Thickness(22,16,22,20)};
        Content=new Border {Background=Background,Child=layout};
        var header=new StackPanel();
        DockPanel.SetDock(header,Dock.Top);
        layout.Children.Add(header);
        header.Children.Add(Text(Say("Duvar kâğıtlarını seç","Choose wallpapers"),21));
        var intro=Text(Say("Video ve resimler kopyalanır. Sahneler sessiz MP4 olur. Canlı saat, ses tepkisi ve etkileşimler kayda sabitlenir.",
            "Videos and images are copied. Scenes become silent MP4s. Clocks, audio response and interactions are frozen into the recording."),13);
        intro.Opacity=.8; intro.Margin=new Thickness(0,6,0,14);
        header.Children.Add(intro);
        var footer=new StackPanel();
        DockPanel.SetDock(footer,Dock.Bottom);
        layout.Children.Add(footer);
        var buttons=new WrapPanel {Margin=new Thickness(0,0,0,10)};
        header.Children.Add(buttons);
        void Select(Func<ImportProject,bool> select)
        {
            if(_job!=null) return;
            foreach(var row in _rows) if(row.Check.IsEnabled) row.Check.IsChecked=select(row.Project);
        }
        buttons.Children.Add(ActionButton(Say("Tümü","All"),()=>Select(_=>true)));
        buttons.Children.Add(ActionButton(Say("Sahneler","Scenes"),()=>Select(p=>p.Scene)));
        buttons.Children.Add(ActionButton(Say("Projelerim","My projects"),()=>Select(p=>p.Project.Contains(@"\myprojects\",StringComparison.OrdinalIgnoreCase))));
        buttons.Children.Add(ActionButton(Say("Temizle","Clear"),()=>Select(_=>false)));
        layout.Children.Add(new ScrollViewer {Content=_list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        footer.Children.Add(_controls);
        var caption=Text(Say("Sahne kaydı","Scene recording"),14);
        caption.Margin=new Thickness(0,12,0,8);
        _controls.Children.Add(caption);
        var choices=new WrapPanel();
        foreach(var c in new Control[]{_quality,_fps,_duration,_fade}) choices.Children.Add(c);
        _controls.Children.Add(choices);
        var help=Text(EngineRecorder.Supported ?
            Say("Kayıt sırasında önizlemeyi küçültme. Gerekirse FFmpeg indirilir. Yalnızca DeskWidgets’in başlattığı Wallpaper Engine kapatılır.",
                "Keep the recording window visible. FFmpeg is downloaded if needed. Only Wallpaper Engine started by DeskWidgets will be closed.") :
            Say("Sahne kaydı için Windows 10 1903 veya sonrası gerekir.","Scene recording requires Windows 10 1903 or later."));
        help.Margin=new Thickness(0,9,0,12); help.Opacity=.74;
        _controls.Children.Add(help);
        footer.Children.Add(_status);
        _bar.SetResourceReference(ProgressBar.ForegroundProperty,"Accent");
        footer.Children.Add(_bar);
        var commands=new WrapPanel();
        footer.Children.Add(commands);
        _start=ActionButton(Say("Seçilenleri içe aktar","Import selected"),()=>_=Run());
        _start.SetResourceReference(BackgroundProperty,"Accent");
        _start.IsEnabled=false;
        _cancel=ActionButton(Say("Kapat","Close"),()=>{if(_job!=null)_job.Cancel(); else Close();});
        commands.Children.Add(_start);
        commands.Children.Add(_cancel);
        commands.Children.Add(ActionButton(Say("Klasörü aç","Open folder"),()=>{
            try
            {
                Directory.CreateDirectory(WallpaperImport.Library);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(WallpaperImport.Library){UseShellExecute=true});
            }
            catch(Exception ex){_status.Text=ex.Message;}
        }));
        Closing+=(_,e)=>{ if(_job!=null){e.Cancel=true;_close=true;_job.Cancel();} };
        Loaded+=async (_,_)=>{
            _status.Text=Say("Steam projeleri taranıyor…","Scanning Steam projects…");
            try
            {
                var items=await Task.Run(()=>Wallpaper.EngineLibrary(true)?.Usable.Distinct(StringComparer.OrdinalIgnoreCase)
                    .Select(ImportProject.Read).OfType<ImportProject>().OrderBy(p=>p.Title).ToList());
                if(!IsLoaded) return;
                if(items==null || items.Count==0){_status.Text=Say("Uygun proje bulunamadı.","No compatible projects found.");return;}
                foreach(var item in items) AddRow(item);
                UpdateCount();
            }
            catch(Exception e){_status.Text=e.Message;}
        };
    }

    private void AddRow(ImportProject project)
    {
        var state=Text(project.Scene?"Scene → MP4":project.Web?"Web":Path.GetExtension(project.File).TrimStart('.').ToUpperInvariant());
        state.Opacity=.8;
        var row=new DockPanel {Width=Math.Max(280,Math.Min(550,ActualWidth-138))};
        var image=new Image {Width=68,Height=39,Stretch=Stretch.UniformToFill,Margin=new Thickness(0,0,12,0)};
        if(project.Preview!=null) Dispatcher.InvokeAsync(()=>{
            if(image.IsLoaded) image.Source=ShellIcon.Thumbnail(project.Preview,136);
        },System.Windows.Threading.DispatcherPriority.Background);
        row.Children.Add(image);
        DockPanel.SetDock(state,Dock.Right);
        row.Children.Add(state);
        var name=Text(project.Title,13);
        name.TextWrapping=TextWrapping.NoWrap;name.TextTrimming=TextTrimming.CharacterEllipsis;
        row.Children.Add(name);
        var check=new CheckBox {Content=row,VerticalContentAlignment=VerticalAlignment.Center,
            Padding=new Thickness(9,4,2,4),ToolTip=project.Project, IsEnabled=!project.Scene || EngineRecorder.Supported};
        check.Checked+=(_,_)=>UpdateCount();
        check.Unchecked+=(_,_)=>UpdateCount();
        _list.Children.Add(check);
        _rows.Add((project,check,state));
    }
    private void UpdateCount()
    {
        if(_job!=null) return;
        int count=_rows.Count(r=>r.Check.IsChecked==true);
        _status.Text=Say($"{count} / {_rows.Count} seçildi",$"{count} / {_rows.Count} selected");
        _start.IsEnabled=count>0;
    }
    private async Task Run()
    {
        if(_job!=null) return;
        var selected=_rows.Where(r=>r.Check.IsChecked==true).ToArray();
        var bounds=System.Windows.Forms.Screen.PrimaryScreen?.Bounds;
        int shortest=bounds is { } size ? Math.Min(size.Width,size.Height) : 1080;
        int automatic=shortest switch { <=720=>720, <=1080=>1080, <=1440=>1440, _=>2160 };
        bool ac=System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus==System.Windows.Forms.PowerLineStatus.Online;
        int height=new[]{automatic,720,1080,1440,2160}[_quality.SelectedIndex];
        int fps=_fps.SelectedIndex switch {1=>30,2=>60,_=>ac && height<=1080 && RenderCapability.Tier>=0x20000 ? 60:30};
        var options=new CaptureOptions(height,fps,
            new[]{15,30,60,120}[_duration.SelectedIndex],_fade.IsChecked==true?1:0);
        using var stop=new CancellationTokenSource();
        _job=stop;
        _start.IsEnabled=_controls.IsEnabled=_list.IsEnabled=false;
        _cancel.Content=Say("İptal","Cancel");
        int ok=0,failed=0,cached=0;
        try
        {
            using var service=new WallpaperImport(WallpaperImport.Library);
            for(int i=0;i<selected.Length && !stop.IsCancellationRequested;i++)
            {
                var row=selected[i];
                int index=i;
                _status.Text=$"{i+1} / {selected.Length}   ·   {row.Project.Title}" + (row.Project.Scene ? $"   ·   {height}p / {fps} FPS" : "");
                row.Check.BringIntoView();
                row.State.Text="…";
                _bar.Value=(double)i/selected.Length;
                var progress=new Progress<double>(value=>{
                    if(_job!=stop || i!=index) return;
                    _bar.Value=(index+value)/selected.Length;
                    row.State.Text=$"{value:P0}";
                });
                try
                {
                    var result=await Task.Run(()=>service.Import(row.Project,options,((IProgress<double>)progress).Report,stop.Token));
                    var list=_manager.Settings.Wallpapers;
                    bool active=string.Equals(_manager.Settings.Wallpaper,row.Project.Project,StringComparison.OrdinalIgnoreCase);
                    list.RemoveAll(p=>p.Equals(row.Project.Project,StringComparison.OrdinalIgnoreCase));
                    if(!list.Contains(result.Path,StringComparer.OrdinalIgnoreCase)) list.Add(result.Path);
                    if(active) Wallpaper.Apply(_manager,result.Path);
                    else _manager.Save();
                    Imported++; ok++;
                    if(result.Cached) cached++;
                    row.State.Text=result.Cached?Say("Mevcut","Existing"):Say("Hazır","Ready");
                    row.Check.IsChecked=false;
                    row.Check.ToolTip=result.Path;
                }
                catch(OperationCanceledException) when(stop.IsCancellationRequested){row.State.Text=Say("İptal edildi","Cancelled");break;}
                catch(Exception e)
                {
                    failed++; row.State.Text=Say("Hata","Failed");
                    row.Check.ToolTip=e.Message;
                    Logger.Error("Wallpaper import",e);
                }
            }
        }
        finally
        {
            _job=null;
            _controls.IsEnabled=_list.IsEnabled=true;
            _cancel.Content=Say("Kapat","Close");
            UpdateCount();
            if(!stop.IsCancellationRequested) _bar.Value=1;
            _status.Text=(stop.IsCancellationRequested?Say("İptal edildi · ","Cancelled · "):"")+
                Say($"Yeni {ok-cached} · Mevcut {cached} · Hata {failed}",$"New {ok-cached} · Existing {cached} · Failed {failed}")+
                (failed==0?"":Say(" · Ayrıntı için hatalı satırın üzerine gel."," · Hover over a failed row for details."));
            if(_close) Close();
        }
    }
}
