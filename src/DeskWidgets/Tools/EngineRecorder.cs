using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using static DeskWidgets.Tools.ImportProject;

namespace DeskWidgets.Tools;

// Only the uniquely named pop-out is captured. Never issue a global stop or change monitor assignments.
internal sealed class EngineRecorder : IDisposable
{
    private Process? _owned;
    private string? _encoder;
    private string? _exe;
    internal static bool Supported=>OperatingSystem.IsWindowsVersionAtLeast(10,0,18362);

    private static Process Launch(string exe,params string[] args)
    {
        var info=new ProcessStartInfo(exe){WorkingDirectory=Path.GetDirectoryName(exe)!,UseShellExecute=false,CreateNoWindow=true};
        foreach(string arg in args) info.ArgumentList.Add(arg);
        return Process.Start(info) ?? throw new InvalidOperationException();
    }

    private async Task<string> Start(CancellationToken token)
    {
        var paths=(Wallpaper.SteamLibraries() ?? []).SelectMany(root=>new[]{"wallpaper64.exe","wallpaper32.exe"}
            .Select(n=>Path.Combine(root,"steamapps","common","wallpaper_engine",n))).Where(File.Exists).ToList();
        foreach(string path in paths)
            foreach(var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path)))
                using(process)
                    if(string.Equals(process.MainModule?.FileName,path,StringComparison.OrdinalIgnoreCase)) return path;
        _exe=paths.FirstOrDefault() ?? throw new FileNotFoundException(Say("Wallpaper Engine bulunamadı.","Wallpaper Engine not found."));
        _owned=Launch(_exe,"-silent");
        await Task.Delay(3500,token);
        if(_owned.HasExited) throw new InvalidOperationException(Say("Wallpaper Engine başlatılamadı.","Wallpaper Engine failed to start."));
        return _exe;
    }

    public void Dispose()
    {
        if(_owned==null) return;
        using var process=_owned;
        _owned=null;
        try
        {
            if(process.HasExited || process.MainModule?.FileName!=_exe) return;
            if(!process.CloseMainWindow() || !process.WaitForExit(1500))
            {
                if(!process.HasExited) process.Kill();
                process.WaitForExit(2500);
            }
        }
        catch(Exception e){DeskWidgets.Core.Logger.Error("Wallpaper Engine",e);}
    }

    private static async Task Run(string[] args,int seconds,Action<double> progress,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var info=new ProcessStartInfo(GifConverter.FfmpegPath){UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardError=true,RedirectStandardOutput=true};
        foreach(var a in new[]{"-nostdin","-loglevel","error","-progress","pipe:1"}.Concat(args)) info.ArgumentList.Add(a);
        using var proc=Process.Start(info) ?? throw new InvalidOperationException();
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(seconds*4+30));
        var errors=proc.StandardError.ReadToEndAsync();
        try
        {
            while(await proc.StandardOutput.ReadLineAsync(timeout.Token) is { } line)
                if(line.StartsWith("out_time_us=") && long.TryParse(line.AsSpan(12),out long us))
                    progress(Math.Clamp(us/1000000d/seconds,0,1));
            await proc.WaitForExitAsync(timeout.Token);
            if(proc.ExitCode!=0) throw new IOException((await errors).Trim() is {Length:>0} msg ? msg[..Math.Min(300,msg.Length)] : "FFmpeg");
        }
        catch(OperationCanceledException) when(!token.IsCancellationRequested){throw new TimeoutException("FFmpeg");}
        finally
        {
            if(!proc.HasExited)
            {
                try { proc.Kill(); } catch(InvalidOperationException) { }
                await proc.WaitForExitAsync();
                await errors;
            }
        }
    }

    // Keep detail in motion and gradients without a resolution-dependent bitrate ceiling.
    private static string[] Quality(string encoder)=>encoder switch
    {
        "h264_nvenc"=>["-preset","p5","-tune","hq","-rc","vbr","-cq","14","-b:v","0"],
        "h264_qsv"=>["-global_quality","14"],
        "h264_amf"=>["-quality","quality","-rc","cqp","-qp_i","12","-qp_p","14","-qp_b","14"],
        _=>["-preset","veryfast","-crf","14"]
    };

    private async Task<string> Encoder(int w,int h,CancellationToken token)
    {
        if(_encoder!=null) return _encoder;
        foreach(string candidate in new[]{"h264_nvenc","h264_qsv","h264_amf"})
        {
            try
            {
                await Run(["-f","lavfi","-i",$"color=s={w}x{h}","-frames:v","1","-c:v",candidate,..Quality(candidate),"-f","null","-"],1,_=>{},token);
                return _encoder=candidate;
            }
            catch(IOException) { }
        }
        return _encoder="libx264";
    }

    internal async Task Record(ImportProject item,string output,CaptureOptions opt,Action<double> progress,CancellationToken token)
    {
        if(!Supported) throw new PlatformNotSupportedException("Windows 10 1903+");
        if(!File.Exists(GifConverter.FfmpegPath) || !File.Exists(Path.Combine(Downloader.ToolsFolder,"ffprobe.exe")))
            await Downloader.InstallAsync(new Progress<(string Text,double Percent)>(),token,true);
        int w=opt.Width,h=opt.Height;
        if(item.Preview!=null)
        {
            try
            {
                using var stream=File.OpenRead(item.Preview);
                var image=System.Windows.Media.Imaging.BitmapDecoder.Create(stream,
                    System.Windows.Media.Imaging.BitmapCreateOptions.IgnoreColorProfile,System.Windows.Media.Imaging.BitmapCacheOption.OnDemand).Frames[0];
                if(image.PixelHeight>image.PixelWidth) (w,h)=(h,w);
            }
            catch(Exception e) when(e is NotSupportedException or IOException or ArgumentException) { }
        }
        string encoder=await Encoder(w,h,token);
        var exe=await Start(token);
        token.ThrowIfCancellationRequested();
        string title="DeskWidgets-"+Guid.NewGuid().ToString("N");
        using var launch=Launch(exe,"-control","openWallpaper","-file",item.File,"-playInWindow",title,
            "-width",w.ToString(),"-height",h.ToString(),"-borderless");
        nint window=0;
        int fade=opt.Fade,seconds=opt.Seconds,fps=opt.Fps;
        async Task Encode(string[] input,string dest,int length,Action<double> report)
        {
            Task Execute()=>Run([..input,"-an","-t",length.ToString(),"-c:v",encoder,..Quality(encoder),
                "-pix_fmt","yuv420p","-movflags","+faststart",dest],length,report,token);
            try { await Execute(); }
            catch(IOException) when(encoder!="libx264" && !token.IsCancellationRequested)
            {
                File.Delete(dest);
                encoder=_encoder="libx264";
                await Execute();
            }
        }
        try
        {
            for(int i=0;i<65 && window==0;i++)
            {
                await Task.Delay(200);
                window=Find(title);
                if(i>=10) token.ThrowIfCancellationRequested();
            }
            if(window==0) throw new TimeoutException(Say("Sahne penceresi bulunamadı.","Scene window not found."));
            await Task.Delay(2200,token);
            if(window!=Find(title)) throw new InvalidOperationException("Wallpaper Engine");
            string filter=$"gfxcapture=hwnd={window}:capture_cursor=0:max_framerate={fps}:output_fmt=bgra,hwdownload,format=bgra,fps={fps},scale={w}:{h}:flags=lanczos:out_color_matrix=bt709,setsar=1,format=yuv420p";
            // Retain just the opening second for the seam. Encode the finished loop once.
            if(fade>0)
                filter+=$",split=2[body][head];[head]trim=end_frame={fade*fps},setpts=PTS-STARTPTS[first];"+
                    $"[body]trim=start_frame={fade*fps},setpts=PTS-STARTPTS[main];"+
                    $"[main][first]xfade=transition=fade:duration={fade}:offset={seconds-fade},format=yuv420p";
            await Encode(["-filter_complex",filter,"-colorspace","bt709","-color_primaries","bt709","-color_trc","bt709"],output,seconds,v=>progress(.98*v));
            if(window!=Find(title)) throw new IOException(Say("Kayıt penceresi kapatıldı.","Recording window closed."));
        }
        finally
        {
            if(window!=0 && Find(title)==window) PostMessage(window,0x10,0,0);
        }
        var probeInfo=new ProcessStartInfo(Path.Combine(Downloader.ToolsFolder,"ffprobe.exe"))
        {
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,
            ArgumentList={"-v","error","-select_streams","v:0","-show_entries","stream=duration,width,height,avg_frame_rate","-of","json",output}
        };
        using(var probe=Process.Start(probeInfo) ?? throw new InvalidOperationException())
        {
            using var abort=token.Register(()=>{try{if(!probe.HasExited) probe.Kill();}catch(InvalidOperationException){}});
            string metadata=await probe.StandardOutput.ReadToEndAsync();
            await probe.WaitForExitAsync();
            token.ThrowIfCancellationRequested();
            using var info=System.Text.Json.JsonDocument.Parse(metadata);
            var stream=info.RootElement.GetProperty("streams")[0];
            if(stream.GetProperty("width").GetInt32()!=w || stream.GetProperty("height").GetInt32()!=h ||
                stream.GetProperty("avg_frame_rate").GetString()!=$"{fps}/1")
                throw new IOException(Say("Kayıt seçilen kaliteyi karşılamıyor.","Recording does not meet the selected quality."));
            if(!double.TryParse(stream.GetProperty("duration").GetString(),System.Globalization.CultureInfo.InvariantCulture,out var observed) ||
                !(Math.Abs(observed-seconds)<.15)) throw new IOException(Say("Kayıt eksik.","Incomplete recording."));
        }
        await Run(["-v","error","-xerror","-i",output,"-frames:v","1","-f","null","-"],1,_=>{},token);
    }

    private static nint Find(string title)
    {
        nint found=0;
        var text=new StringBuilder(512);
        EnumWindows((handle,_)=>{
            if(GetWindowText(handle,text,text.Capacity)>0 && text.ToString().Contains(title,StringComparison.Ordinal))
            {found=handle;return false;}
            return true;
        },0);
        return found;
    }
    private delegate bool EnumProc(nint handle,nint data);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback,nint data);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetWindowText(nint hwnd,StringBuilder text,int count);
    [DllImport("user32.dll")] private static extern bool PostMessage(nint hwnd,uint message,nint w,nint l);
}
