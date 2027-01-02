using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DeskWidgets.Core;
using DeskWidgets.Tools;

namespace DeskWidgets.Docking;

public sealed partial class DockWindow
{
    private DockSlot? _lit, _target;
    private Popup? _fan;
    private bool _otherCovered;
    private readonly List<DockItem> _recent = new();
    private System.Windows.Shapes.Ellipse? _ring;
    private TextBlock? _badge;

    private void SlideLight(DockSlot slot, ScaleTransform scale)
    {
        var offset = new TranslateTransform();
        var stretch = new ScaleTransform();
        slot.Dot.RenderTransform = new TransformGroup { Children = { scale, stretch, offset } };
        if (_lit != null && _lit != slot && slot.Holder.IsLoaded)
        {
            var dx = _lit.Holder.TranslatePoint(new Point(),slot.Holder).X;
            offset.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(dx,0,TimeSpan.FromMilliseconds(245))
            { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior=FillBehavior.Stop });
            // Giderken hareket yönünde uzar, varınca normal boyuna döner.
            stretch.BeginAnimation(ScaleTransform.ScaleXProperty,new DoubleAnimation(1,1.7,TimeSpan.FromMilliseconds(120))
            { AutoReverse=true, FillBehavior=FillBehavior.Stop });
        }
        _lit = slot;
    }

    private static readonly Brush ReflectionMask = CreateReflectionMask();
    private static Brush CreateReflectionMask()
    {
        var mask = new LinearGradientBrush(new GradientStopCollection
        {
            new(Color.FromArgb(55,255,255,255),0),
            new(Color.FromArgb(17,255,255,255),.45),
            new(Color.FromArgb(0,255,255,255),1)
        },new Point(0,0),new Point(0,9)) { MappingMode=BrushMappingMode.Absolute };
        mask.Freeze();
        return mask;
    }

    private void Reflect(Grid holder, Image icon)
    {
        // Reuse the decoded source and clip the mirror to the small strip beneath the icon.
        var strip = new Canvas { Height=9, ClipToBounds=true, VerticalAlignment=VerticalAlignment.Bottom,
            IsHitTestVisible=false,
            // Mutlak koordinat: göreli geçiş taşan simgenin boyuna yayılır ve yansıma keskin bir çizgiyle biter.
            OpacityMask=ReflectionMask };
        var mirror = new Image { Source=icon.Source, Width=IconSize, Height=IconSize, RenderTransformOrigin=new Point(.5,.5),
            RenderTransform=new ScaleTransform(1,-1) };
        Canvas.SetLeft(mirror,(Slot-IconSize)/2);
        Canvas.SetTop(mirror,-IconSize*.1);
        strip.Children.Add(mirror);
        holder.Children.Insert(0,strip);
    }

    private DockSlot? GroupTarget(DockSlot moved, DragEventArgs e)
    {
        if (moved.Entry.Pinned is not { Children:null } pin || _manager.Settings.DockItems is not { } pins) return null;
        foreach (var candidate in _slots)
        {
            if (candidate.Entry.Pinned is not { } other || candidate == moved) continue;
            var p = e.GetPosition(candidate.Holder);
            if (p.Y >= 0 && p.Y < candidate.Holder.ActualHeight && StartPanel.IntoGroup(p.X,candidate.Holder.ActualWidth)
                && StartPanel.CanGroup(pins,pin.Id,other.Id)) return candidate;
        }
        return null;
    }

    private void Highlight(DockSlot? target)
    {
        if (_target == target) return;
        if (_target?.Holder is Grid old) old.Background=Brushes.Transparent;
        _target=target;
        if (target?.Holder is Grid grid) grid.Background=ThemeService.Tone("#44FFFFFF");
    }

    private FrameworkElement GroupArt(List<DockItem> children)
    {
        var grid=new UniformGrid { Rows=2, Columns=2, Margin=new Thickness(3) };
        foreach (var child in children.Take(4))
            grid.Children.Add(new Image { Margin=new Thickness(1), Source=ShellIcon.Get(
                Path.IsPathFullyQualified(child.Id) ? child.Id : "shell:AppsFolder\\"+child.Id) });
        return new Border { Width=IconSize, Height=IconSize, Background=ThemeService.Tone("#40B8CFFF"),
            CornerRadius=new CornerRadius(10), Child=grid, RenderTransform=new TranslateTransform() };
    }

    private void CloseFan()
    {
        if (_fan != null) _fan.IsOpen=false;
        _fan=null;
    }

    private async void FolderFan(FrameworkElement anchor,string folder)
    {
        Fan(anchor,new[]{new DockItem(folder,folder)});
        var popup=_fan;
        var files=await Task.Run(() => {
            try { return Directory.EnumerateFileSystemEntries(folder).Take(8).Select(f=>new DockItem(Path.GetFileName(f),f)).ToArray(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return []; }
        });
        if (popup != null && popup == _fan && files.Length>0)
            Fan(anchor,files.Append(new DockItem(folder,folder)));
    }

    private void Fan(FrameworkElement anchor,IEnumerable<DockItem> items)
    {
        ClosePreview();
        CloseFan();
        var panel=new StackPanel { Margin=new Thickness(4,8,4,8) };
        foreach (var item in items)
        {
            var move=new TranslateTransform();
            var row=new Button { Content=new TextBlock { Text=item.Name, TextTrimming=TextTrimming.CharacterEllipsis,
                MaxWidth=210, Foreground=ThemeService.Ink }, ToolTip=item.Id, RenderTransform=move,
                HorizontalAlignment=HorizontalAlignment.Right, Margin=new Thickness(0,2,Math.Min(30,panel.Children.Count*4),2),
                Padding=new Thickness(12,6,12,6) };
            row.Click+=(_,_)=>{ CloseFan(); Launch(item.Id); };
            panel.Children.Add(row);
            if (SystemParameters.ClientAreaAnimation)
                move.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(24,0,TimeSpan.FromMilliseconds(180+Math.Min(8,panel.Children.Count)*12))
                { EasingFunction=new QuadraticEase { EasingMode=EasingMode.EaseOut }, FillBehavior=FillBehavior.Stop });
        }
        if (panel.Children.Count==0) return;
        var shell=Glass.Capsule(new ScrollViewer { Content=panel, VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            MaxHeight=Math.Min(410,SystemParameters.WorkArea.Height*.65) });
        shell.SetResourceReference(Border.BackgroundProperty,"GlassPopup");
        var popup=new Popup { PlacementTarget=anchor, Placement=PlacementMode.Top, StaysOpen=false,
            AllowsTransparency=true, Child=shell };
        popup.Closed+=(_,_)=>{ if (_fan==popup) _fan=null; };
        _fan=popup;
        popup.IsOpen=true;
    }

    private void RememberActive()
    {
        if (!_manager.Settings.DockShowRecent) return;
        var app=_running.FirstOrDefault(a=>a.Windows.Contains(_lastActive));
        if (app == null || PinnedItem(app) is not { } item) return;
        Remember(_recent,item);
    }

    internal static void Remember(List<DockItem> items,DockItem item)
    {
        items.RemoveAll(i=>i.Id.Equals(item.Id,StringComparison.OrdinalIgnoreCase));
        items.Insert(0,item);
        if (items.Count>3) items.RemoveRange(3,items.Count-3);
    }

    private Grid Symbol(string glyph) => new() { Width=IconSize,Height=IconSize,Children={
        new TextBlock { Text=glyph, FontFamily=(FontFamily)FindResource("IconFont"), FontSize=IconSize*.6,
            Foreground=ThemeService.Ink, HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center } } };

    private Grid RecentButton()
    {
        var holder=Holder(Symbol("\uE81C"),Dot(),L.T("Son üç uygulama"));
        holder.MouseLeftButtonUp+=(_,_)=>Fan(holder,_recent);
        return holder;
    }

    private Grid DownloadsButton()
    {
        var art=Symbol("\uE896");
        _ring=new System.Windows.Shapes.Ellipse { StrokeThickness=2, Stroke=(Brush)FindResource("Accent"),
            RenderTransformOrigin=new Point(.5,.5), RenderTransform=new RotateTransform(-90) };
        _badge=new TextBlock { Foreground=Brushes.White, Background=Brushes.RoyalBlue, FontSize=11,
            HorizontalAlignment=HorizontalAlignment.Right, VerticalAlignment=VerticalAlignment.Top, Padding=new Thickness(3,0,3,0) };
        art.Children.Add(_ring);
        art.Children.Add(_badge);
        UpdateDownloads();
        var holder=Holder(art,Dot(),L.T("İndirilenler"));
        holder.MouseLeftButtonUp+=(_,_)=>{
            if (Downloader.Jobs.Any(j=>!j.Finished)) DownloadWindow.Open(_manager);
            else FolderFan(holder,_manager.Settings.DownloadFolder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads"));
        };
        holder.MouseRightButtonUp+=(_,_)=>DownloadWindow.Open(_manager);
        return holder;
    }

    private void UpdateDownloads()
    {
        if (_ring == null || _badge == null) return;
        int count=0;
        double total=0;
        foreach (var job in Downloader.Jobs)
            if (!job.Finished) { count++; total+=Math.Clamp(job.Percent,0,100); }
        _ring.Visibility=_badge.Visibility=count>0 ? Visibility.Visible : Visibility.Collapsed;
        if (count==0) return;
        _badge.Text=count.ToString();
        double circumference=Math.PI*(IconSize-2)/2;
        double progress=circumference*total/(count*100);
        if (_ring.StrokeDashArray.Count==0 || _ring.StrokeDashArray[0]!=progress)
            _ring.StrokeDashArray=new DoubleCollection { progress,circumference };
    }
}
