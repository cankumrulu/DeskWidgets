using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

internal sealed record CaptureOptions(int Height=2160,int Fps=60,int Seconds=30,int Fade=1)
{
    public int Width=>Height*16/9;
    public bool Valid=>Height is 720 or 1080 or 1440 or 2160 && Fps is 30 or 60 &&
        Seconds is >=2 and <=120 && Fade>=0 && Fade<=Seconds/2;
}

internal sealed record ImportProject(string Project,string Title,string File,string? Preview,bool Scene,bool Web)
{
    internal string Folder=>Path.GetDirectoryName(Project)!;
    internal static string Say(string tr,string en)=>L.Language=="en"?en:tr;

    internal static bool Safe(string root,string file)
    {
        string dir=Path.GetFullPath(root);
        if(!System.IO.File.Exists(file) || System.IO.File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint)) return false;
        var relative=Path.GetRelativePath(dir,file);
        if(Path.IsPathRooted(relative) || relative.Contains(':')) return false;
        foreach(string part in relative.Split(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar))
        {
            if(part is ".." or "." or "") return false;
            dir=Path.Combine(dir,part);
            if(System.IO.File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint)) return false;
        }
        return true;
    }

    internal static ImportProject? Read(string project)
    {
        try
        {
            project=Path.GetFullPath(project);
            var root=Path.GetDirectoryName(project)!;
            if(!Safe(root,project) || new FileInfo(project).Length>4*1024*1024) return null;
            using var doc=JsonDocument.Parse(System.IO.File.ReadAllText(project));
            string Text(string name)=>doc.RootElement.TryGetProperty(name,out var value) &&
                value.ValueKind==JsonValueKind.String ? value.GetString()! : "";
            bool scene=Text("type").Equals("scene",StringComparison.OrdinalIgnoreCase);
            var ordinary=scene ? null : Wallpaper.Resolve(project);
            if(!scene && ordinary==null) return null;
            string file=ordinary?.File ?? Path.Combine(root,"scene.pkg");
            if(scene && !System.IO.File.Exists(file))
            {
                var entry=Text("file") is {Length:>0} name ? name : "scene.json";
                if(!entry.EndsWith(".json",StringComparison.OrdinalIgnoreCase) || entry.Equals("project.json",StringComparison.OrdinalIgnoreCase)) return null;
                file=Path.GetFullPath(Path.Combine(root,entry));
            }
            if(!Safe(root,file)) return null;
            var preview=Path.GetFullPath(Path.Combine(root,Text("preview")));
            if(!Safe(root,preview) || Wallpaper.KindOf(preview) is not (WallpaperKind.Image or WallpaperKind.Media)) preview=null;
            return new(project,Text("title") is {Length:>0} title ? title : Path.GetFileName(root),
                file,preview,scene,ordinary?.Kind==WallpaperKind.Web);
        }
        catch(Exception e) when(e is JsonException or IOException or ArgumentException or InvalidOperationException or UnauthorizedAccessException){return null;}
    }
}

internal sealed class WallpaperImport(string root) : IDisposable
{
    internal static readonly string Library=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DeskWidgets","Wallpapers");
    private readonly EngineRecorder _recorder=new();
    public void Dispose()=>_recorder.Dispose();

    private static IEnumerable<string> Assets(string dir,CancellationToken token)
    {
        var stack=new Stack<string>();
        stack.Push(dir);
        int count=0;
        while(stack.TryPop(out var current))
        foreach(var path in Directory.EnumerateFileSystemEntries(current))
        {
            token.ThrowIfCancellationRequested();
            if(++count>20000) throw new InvalidDataException("Too many files");
            var attr=System.IO.File.GetAttributes(path);
            if(attr.HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException("Linked folder");
            if(attr.HasFlag(FileAttributes.Directory)) stack.Push(path);
            else if(Path.GetExtension(path).ToLowerInvariant() is not (".exe" or ".dll" or ".bat" or ".cmd" or ".ps1" or ".lnk" or ".msi")) yield return path;
        }
    }

    internal static void CheckSpace(string dir,long bytes)
    {
        if(new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dir))!).AvailableFreeSpace<bytes+(256L<<20))
            throw new IOException(ImportProject.Say("Yeterli disk alanı yok.","Not enough disk space."));
    }

    internal async Task<(string Path,bool Cached)> Import(ImportProject item,CaptureOptions options,Action<double> progress,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if(!options.Valid || !ImportProject.Safe(item.Folder,item.File)) throw new InvalidDataException();
        var assets=item.Web ? Assets(item.Folder,token).OrderBy(p=>p,StringComparer.OrdinalIgnoreCase).ToArray() : new[]{item.File};
        var inputs=assets.Append(item.Project).ToList();
        if(item.Preview!=null) inputs.Add(item.Preview);
        if(item.Scene && item.File.EndsWith(".json",StringComparison.OrdinalIgnoreCase)) inputs.AddRange(Assets(item.Folder,token));
        var signature=new StringBuilder();
        foreach(var path in inputs)
        {
            var info=new FileInfo(path);
            signature.Append(info.FullName.ToUpperInvariant()).Append('|').Append(info.Length).Append('|').Append(info.LastWriteTimeUtc.Ticks).AppendLine();
        }
        if(item.Scene) signature.Append("hq-v2|").Append(options);
        string key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(signature.ToString())))[..32];
        string target=Path.Combine(root,key), manifest=Path.Combine(target,"project.json");
        if(Wallpaper.Resolve(manifest) is { } existing && new FileInfo(existing.File).Length>0)
        {
            progress(1);
            return (manifest,true);
        }
        if(Directory.Exists(target)) throw new IOException(ImportProject.Say("Yerel kopya eksik.","Incomplete local copy."));
        Directory.CreateDirectory(root);
        long total=item.Scene ? (long)options.Width*options.Height*(options.Seconds+options.Fade)*options.Fps/5 :
            assets.Sum(f=>new FileInfo(f).Length);
        CheckSpace(root,total);
        string temp=Directory.CreateDirectory(Path.Combine(root,".import-"+Guid.NewGuid().ToString("N"))).FullName;
        long done=0;
        async Task Copy(string source,string dest,bool report)
        {
            if(!ImportProject.Safe(item.Folder,source)) throw new InvalidDataException();
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            await using var input=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.Read,65536,true);
            await using var output=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true);
            byte[] buffer=new byte[131072];
            int count;
            long previous=done;
            while((count=await input.ReadAsync(buffer,token))>0)
            {
                await output.WriteAsync(buffer.AsMemory(0,count),token);
                done+=count;
                if(report && done-previous>=1048576) {progress(.97*done/Math.Max(1,total)); previous=done;}
            }
        }
        try
        {
            string relative=item.Scene ? "wallpaper.mp4" : item.Web ? Path.Combine("web",Path.GetRelativePath(item.Folder,item.File)) : "wallpaper"+Path.GetExtension(item.File);
            var file=Path.Combine(temp,relative);
            if(item.Scene) await _recorder.Record(item,file,options,progress,token);
            else foreach(var asset in assets)
                await Copy(asset,item.Web ? Path.Combine(temp,"web",Path.GetRelativePath(item.Folder,asset)) : file,true);
            if(!System.IO.File.Exists(file) || new FileInfo(file).Length==0) throw new InvalidDataException();
            string preview=relative;
            if(item.Preview is { } picture && picture!=item.File)
            {
                preview="preview"+Path.GetExtension(picture);
                await Copy(picture,Path.Combine(temp,preview),false);
            }
            using var original=JsonDocument.Parse(await File.ReadAllTextAsync(item.Project,token));
            var metadata=new { title=item.Title, type=item.Web ? "web" : Wallpaper.KindOf(file)==WallpaperKind.Image ? "image" : "video",
                file=relative,preview,general=item.Web && original.RootElement.TryGetProperty("general",out var general)?general:(JsonElement?)null,
                personal=item.Project.Contains(@"\myprojects\",StringComparison.OrdinalIgnoreCase) };
            string local=Path.Combine(temp,"project.json");
            await File.WriteAllTextAsync(local,JsonSerializer.Serialize(metadata),token);
            if(Wallpaper.Resolve(local)==null) throw new InvalidDataException();
            token.ThrowIfCancellationRequested();
            Directory.Move(temp,target);
            progress(1);
            return (manifest,false);
        }
        finally
        {
            // Windows can release the capture file slightly after the encoder exits.
            for(int retry=0;Directory.Exists(temp);retry++)
            {
                try { Directory.Delete(temp,true); break; }
                catch(IOException) when(retry<12) { await Task.Delay(150); }
                catch(UnauthorizedAccessException) when(retry<12) { await Task.Delay(150); }
            }
        }
    }
}
