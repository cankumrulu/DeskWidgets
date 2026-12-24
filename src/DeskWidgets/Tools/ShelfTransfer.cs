using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace DeskWidgets.Tools;

internal sealed record ShelfTransferProgress(string Current, int Processed, int Total, long Bytes, long TotalBytes,
    TimeSpan? Remaining = null, bool Preparing = false)
{
    public double Percent => TotalBytes > 0 ? Math.Clamp(Bytes * 100.0 / TotalBytes, 0, 100) :
        Total > 0 ? Math.Clamp(Processed * 100.0 / Total, 0, 100) : 0;
}

internal sealed record ShelfTransferResult(int Completed, int Failed, bool Cancelled, IReadOnlyList<string> Errors);

/// <summary>Windows dosya kopyalama altyapısıyla iptal edilebilir, üzerine yazmayan raf aktarımı.</summary>
internal static class ShelfTransfer
{
    private sealed record SourceFile(string Path, string Relative, long Length);
    private sealed record SourceItem(string Path, bool Directory, List<string> Directories, List<SourceFile> Files);
    private delegate uint CopyProgress(long total, long transferred, long streamSize, long streamTransferred,
        uint streamNumber, uint reason, IntPtr source, IntPtr destination, IntPtr data);

    public static Task<ShelfTransferResult> RunAsync(IEnumerable<string> sources, string destination, bool move,
        IProgress<ShelfTransferProgress> progress, CancellationToken cancellation) =>
        Task.Run(() => Run(sources.ToArray(), destination, move, progress, cancellation), CancellationToken.None);

    private static ShelfTransferResult Run(string[] sources, string destination, bool move,
        IProgress<ShelfTransferProgress> progress, CancellationToken cancellation)
    {
        var errors = new List<string>();
        int completed = 0, failed = 0, processed = 0, total = 0;
        long bytes = 0, totalBytes = 0;
        var watch = new Stopwatch();
        bool cancelled = false;
        void Error(string path, Exception error)
        {
            failed++;
            errors.Add($"{path}\n{error.Message}");
        }
        void Report(string current, long currentBytes = 0)
        {
            long done = Math.Min(totalBytes, bytes + currentBytes);
            TimeSpan? remaining = watch.Elapsed.TotalSeconds >= 1 && done > 0 && done < totalBytes
                ? TimeSpan.FromSeconds(Math.Min(TimeSpan.MaxValue.TotalSeconds / 2,
                    watch.Elapsed.TotalSeconds * (totalBytes - done) / done)) : null;
            progress.Report(new ShelfTransferProgress(current, processed, total, done, totalBytes, remaining));
        }
        try
        {
            destination = Path.GetFullPath(destination);
            if (!System.IO.Directory.Exists(destination)) throw new DirectoryNotFoundException("Hedef klasör bulunamadı.");
            var plans = new List<SourceItem>();
            var paths = sources.Select(path => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var roots = paths.Where(source => !paths.Any(parent => parent != source &&
                System.IO.Directory.Exists(parent) && IsWithin(parent, source))).ToArray();
            foreach (var source in roots)
            {
                cancellation.ThrowIfCancellationRequested();
                progress.Report(new ShelfTransferProgress(Path.GetFileName(source), 0, 0, 0, 0, Preparing: true));
                try
                {
                    bool directory = (File.GetAttributes(source) & FileAttributes.Directory) != 0;
                    if (directory && IsWithin(source, destination))
                        throw new IOException("Bir klasör kendi içine aktarılamaz.");
                    if (move)
                    {
                        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(source));
                        if (name.Length == 0) throw new IOException("Disk kökü aktarılamaz.");
                        // Aynı diskteki taşıma, klasör içeriğini taramadan atomik yeniden adlandırmayla biter.
                        if (TryMove(source, destination, name, directory, cancellation))
                        {
                            completed++;
                            processed++;
                            total++;
                            Report(name);
                            continue;
                        }
                    }
                    var plan = Prepare(source, cancellation);
                    plans.Add(plan);
                    total += plan.Files.Count + plan.Directories.Count;
                    totalBytes += plan.Files.Sum(file => file.Length);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception)
                {
                    Error(source, ex);
                }
            }
            watch.Start();
            foreach (var plan in plans)
            {
                cancellation.ThrowIfCancellationRequested();
                string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(plan.Path));
                if (name.Length == 0) { Error(plan.Path, new IOException("Disk kökü aktarılamaz.")); continue; }
                Report(name);
                try
                {
                    string root = plan.Directory ? CreateTargetDirectory(destination, name, cancellation) : destination;
                    var unavailable = new List<string>();
                    foreach (var directory in plan.Directories)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        try
                        {
                            string target = Path.Combine(root, directory);
                            if (directory.Length > 0) System.IO.Directory.CreateDirectory(target);
                            completed++;
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                        {
                            unavailable.Add(directory);
                            Error(Path.Combine(plan.Path, directory), ex);
                        }
                        processed++;
                        Report(directory.Length == 0 ? name : directory);
                    }
                    foreach (var file in plan.Files)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        try
                        {
                            if (unavailable.Any(directory => directory.Length == 0 ||
                                IsWithin(Path.Combine(plan.Path, directory), file.Path)))
                                throw new IOException("Üst klasör oluşturulamadı.");
                            string folder = plan.Directory
                                ? Path.GetDirectoryName(Path.Combine(root, file.Relative))! : destination;
                            CopyFile(file.Path, folder, Path.GetFileName(file.Path), move,
                                amount => Report(file.Relative, Math.Min(file.Length, amount)), cancellation);
                            completed++;
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception)
                        {
                            Error(file.Path, ex);
                        }
                        processed++;
                        bytes += file.Length;
                        Report(file.Relative);
                    }
                    if (move && plan.Directory)
                    {
                        // Yalnızca boş kalan kaynak klasörleri kaldırılır.
                        foreach (var directory in plan.Directories.AsEnumerable().Reverse())
                        {
                            string path = Path.Combine(plan.Path, directory);
                            if (System.IO.Directory.Exists(path) && !System.IO.Directory.EnumerateFileSystemEntries(path).Any())
                                System.IO.Directory.Delete(path, recursive: false);
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception)
                {
                    Error(plan.Path, ex);
                }
            }
        }
        catch (OperationCanceledException) { cancelled = true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception or ArgumentException)
        {
            Error(destination, ex);
        }
        return new ShelfTransferResult(completed, failed, cancelled || cancellation.IsCancellationRequested, errors);
    }

    private static SourceItem Prepare(string source, CancellationToken cancellation)
    {
        var directories = new List<string>();
        var files = new List<SourceFile>();
        bool folder = System.IO.Directory.Exists(source);
        var pending = new Stack<string>();
        pending.Push(source);
        while (pending.TryPop(out var path))
        {
            cancellation.ThrowIfCancellationRequested();
            FileSystemInfo info = System.IO.Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
            if (info.LinkTarget is not null) throw new IOException("Sembolik bağlantılar aktarılmıyor.");
            if (info is DirectoryInfo directory)
            {
                directories.Add(Path.GetRelativePath(source, path) is "." ? "" : Path.GetRelativePath(source, path));
                foreach (var entry in directory.EnumerateFileSystemInfos())
                {
                    cancellation.ThrowIfCancellationRequested();
                    pending.Push(entry.FullName);
                }
            }
            else
            {
                var file = (FileInfo)info;
                files.Add(new SourceFile(path, folder ? Path.GetRelativePath(source, path) : file.Name, file.Length));
            }
        }
        return new SourceItem(source, folder, directories, files);
    }

    internal static bool IsWithin(string parent, string path)
    {
        var relative = Path.GetRelativePath(parent, path);
        return relative == "." || (!Path.IsPathRooted(relative) && relative != ".." &&
            !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal));
    }

    private static string Candidate(string folder, string name, bool directory, int suffix)
    {
        if (suffix == 1) return Path.Combine(folder, name);
        string extension = directory ? "" : Path.GetExtension(name);
        string stem = directory ? name : Path.GetFileNameWithoutExtension(name);
        return Path.Combine(folder, $"{stem} ({suffix}){extension}");
    }

    private static bool TryMove(string source, string folder, string name, bool directory, CancellationToken cancellation)
    {
        for (int suffix = 1; ; suffix++)
        {
            cancellation.ThrowIfCancellationRequested();
            string target = Candidate(folder, name, directory, suffix);
            if (MoveFileEx(NativePath(source), NativePath(target), 0)) return true;
            int error = Marshal.GetLastWin32Error();
            if (error == 17) return false; // Farklı disk: kopyalama ilerlemesiyle devam edilir.
            if (error is 80 or 183 || File.Exists(target) || System.IO.Directory.Exists(target)) continue;
            throw new Win32Exception(error);
        }
    }

    private static string CreateTargetDirectory(string folder, string name, CancellationToken cancellation)
    {
        for (int suffix = 1; ; suffix++)
        {
            cancellation.ThrowIfCancellationRequested();
            string target = Candidate(folder, name, directory: true, suffix);
            if (CreateDirectory(NativePath(target), IntPtr.Zero)) return target;
            int error = Marshal.GetLastWin32Error();
            if (error is 80 or 183) continue;
            throw new Win32Exception(error);
        }
    }

    internal static void CopyFile(string source, string folder, string name, bool move,
        Action<long> progress, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        using var handle = CreateFile(NativePath(source), 0x80000000u, 5, IntPtr.Zero, 3, 0x08000000, IntPtr.Zero);
        if (handle.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
        string temporary = Path.Combine(folder, $".deskwidgets-{Guid.NewGuid():N}.partial");
        bool ownsTemporary = true;
        bool reported = false;
        Exception? progressError = null;
        var watch = Stopwatch.StartNew();
        CopyProgress report = (_, transferred, _, _, _, _, _, _, _) =>
        {
            if (cancellation.IsCancellationRequested) return 1;
            if (transferred > 0 && (!reported || watch.ElapsedMilliseconds >= 100))
            {
                reported = true;
                try { progress(transferred); }
                catch (Exception ex) { progressError = ex; return 1; }
                watch.Restart();
            }
            return cancellation.IsCancellationRequested ? 1u : 0u;
        };
        IntPtr cancel = Marshal.AllocHGlobal(sizeof(int));
        Marshal.WriteInt32(cancel, 0);
        using var registration = cancellation.Register(() => Marshal.WriteInt32(cancel, 1));
        try
        {
            if (!CopyFileEx(NativePath(source), NativePath(temporary), report, IntPtr.Zero, cancel, 1))
            {
                int error = Marshal.GetLastWin32Error();
                if (error is 80 or 183) ownsTemporary = false;
                if (progressError is not null) throw new IOException("Aktarım ilerlemesi bildirilemedi.", progressError);
                cancellation.ThrowIfCancellationRequested();
                throw new Win32Exception(error);
            }
            cancellation.ThrowIfCancellationRequested();
            using var deleteHandle = move ? OpenForDeletion(source, handle) : null;
            for (int suffix = 1; ; suffix++)
            {
                string target = Candidate(folder, name, directory: false, suffix);
                if (MoveFileEx(NativePath(temporary), NativePath(target), 0)) break;
                int error = Marshal.GetLastWin32Error();
                if (error is 80 or 183 || File.Exists(target) || System.IO.Directory.Exists(target)) continue;
                throw new Win32Exception(error);
            }
            ownsTemporary = false;
            if (move)
            {
                int delete = 1;
                if (!SetFileInformationByHandle(deleteHandle!, 4, ref delete, sizeof(int)))
                    throw new IOException("Hedef kopyası hazır, kaynak dosya kaldırılamadı.", new Win32Exception(Marshal.GetLastWin32Error()));
            }
        }
        finally
        {
            registration.Dispose();
            Marshal.FreeHGlobal(cancel);
            GC.KeepAlive(report);
            if (ownsTemporary && File.Exists(temporary))
            {
                File.SetAttributes(temporary, FileAttributes.Normal);
                File.Delete(temporary);
            }
        }
    }

    private static SafeFileHandle OpenForDeletion(string source, SafeFileHandle original)
    {
        var handle = CreateFile(NativePath(source), 0x10080, 1, IntPtr.Zero, 3, 0, IntPtr.Zero);
        try
        {
            if (handle.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
            if (!GetFileInformationByHandle(original, out var before) || !GetFileInformationByHandle(handle, out var current))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            if (before.Volume != current.Volume || before.IndexHigh != current.IndexHigh || before.IndexLow != current.IndexLow)
                throw new IOException("Kaynak dosya değişti; aktarım durduruldu.");
            return handle;
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    private static string NativePath(string path)
    {
        path = Path.GetFullPath(path);
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) return path;
        return path.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + path[2..] : @"\\?\" + path;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInformation
    {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
        public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool MoveFileEx(string source, string target, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool CreateDirectory(string path, IntPtr security);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool CopyFileEx(string source, string target, CopyProgress progress, IntPtr data, IntPtr cancel, uint flags);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetFileInformationByHandle(SafeFileHandle file, int kind, ref int value, int size);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInformation information);
}
