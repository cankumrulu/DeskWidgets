using DeskWidgets.Tools;
using System.Diagnostics;
using System.Text.Json;

internal static class WallpaperImportTests
{
    internal static async Task Run(bool live)
    {
        var temp=Directory.CreateTempSubdirectory("dw-batch-");
        try
        {
            var root=Path.Combine(temp.FullName,"library");
            using var service=new WallpaperImport(root);
            var opt=new CaptureOptions(Seconds:4);
            if(live)
            {
                var library=Wallpaper.EngineLibrary(true)!.Value.Usable.Select(ImportProject.Read).OfType<ImportProject>().ToArray();
                var captured=new List<string>();
                foreach(var item in new[]{library.First(i=>i.Scene && i.Title=="Golf R Metalik Vişne"),
                    library.First(i=>i.Scene && i.Title=="Crown of Midnight")})
                {
                    var result=await service.Import(item,opt,_=>{},default);
                    captured.Add(result.Path);
                    var local=Wallpaper.Resolve(result.Path)!;
                    if(local.Kind!=WallpaperKind.Media || !local.File.StartsWith(root) || !local.Preview.StartsWith(root)) throw new Exception("external");
                    using var probe=Process.Start(new ProcessStartInfo(Path.Combine(Downloader.ToolsFolder,"ffprobe.exe"))
                    {UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,ArgumentList={"-v","error","-show_entries","stream=width,height,codec_name,duration,avg_frame_rate","-of","json",local.File}})!;
                    using var meta=JsonDocument.Parse(probe.StandardOutput.ReadToEnd());
                    var stream=meta.RootElement.GetProperty("streams")[0];
                    Console.WriteLine(item.Title+" "+stream.GetRawText());
                    if(stream.GetProperty("width").GetInt32()!=3840 || stream.GetProperty("height").GetInt32()!=2160 ||
                        stream.GetProperty("avg_frame_rate").GetString()!="60/1" || stream.GetProperty("codec_name").GetString()!="h264" ||
                        Math.Abs(double.Parse(stream.GetProperty("duration").GetString()!,System.Globalization.CultureInfo.InvariantCulture)-4)>.12)
                        throw new Exception("bad loop");
                    if(!(await service.Import(item,opt,_=>{},default)).Cached) throw new Exception("duplicate");
                }
                using var cancel=new CancellationTokenSource(TimeSpan.FromSeconds(4));
                try {await service.Import(library.First(i=>i.Scene && i.Title=="Crown of Midnight"),opt with {Seconds=10},_=>{},cancel.Token);throw new Exception("not cancelled");}
                catch(OperationCanceledException) when(cancel.IsCancellationRequested){}
                if(Directory.EnumerateDirectories(root,".import-*").Any()) throw new Exception("orphaned");
                service.Dispose();
                foreach(var path in captured)
                {
                    var video=Wallpaper.Resolve(path)!;
                    using var decoder=Process.Start(new ProcessStartInfo(GifConverter.FfmpegPath)
                        {UseShellExecute=false,CreateNoWindow=true,ArgumentList={"-v","error","-xerror","-i",video.File,"-f","null","-"}})!;
                    await decoder.WaitForExitAsync();
                    if(decoder.ExitCode!=0) throw new Exception("Cannot decode offline");
                }
                Console.WriteLine("PASS capture, duration, cache, cancellation, offline decode");
                return;
            }
            var paths=new List<string>();
            foreach(var (kind,file) in new[]{("video","clip.mp4"),("web","index.html"),("image","photo.png")})
            {
                var dir=Directory.CreateDirectory(Path.Combine(temp.FullName,kind)).FullName;
                string project=Path.Combine(dir,"project.json");
                File.WriteAllText(project,JsonSerializer.Serialize(new {type=kind,file,preview="preview.jpg",title="Örnek"}));
                File.WriteAllText(Path.Combine(dir,file),"fixture");
                File.WriteAllText(Path.Combine(dir,"preview.jpg"),"preview");
                File.WriteAllText(Path.Combine(dir,"style.css"),"body{}");
                var item=ImportProject.Read(project)!;
                var result=await service.Import(item,opt,_=>{},default);
                if(result.Cached || !(await service.Import(item,opt,_=>{},default)).Cached) throw new Exception("cache");
                paths.Add(result.Path);
                Directory.Delete(dir,true);
            }
            foreach(var path in paths)
            {
                var loaded=Wallpaper.Resolve(path)!;
                if(File.ReadAllText(loaded.File)!="fixture" || File.ReadAllText(loaded.Preview)!="preview" ||
                    loaded.Kind==WallpaperKind.Web && !File.Exists(Path.Combine(Path.GetDirectoryName(loaded.File)!,"style.css")))
                    throw new Exception("missing assets");
            }
            Console.WriteLine("PASS source removed, independent copies, previews, web assets, cache");
        }
        finally {temp.Delete(true);}
    }
}
