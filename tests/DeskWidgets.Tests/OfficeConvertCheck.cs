using DeskWidgets.Tools;

/// <summary>Elle çalıştırılan denetim (Office gerekir): <c>-- --office &lt;klasör&gt;</c> klasördeki belgeleri çevirir.</summary>
internal static class OfficeConvertCheck
{
    internal static int Run(string folder)
    {
        int failed = 0;
        foreach (var source in Directory.GetFiles(folder).Where(f => OfficeConverter.IsDocument(f) || PdfTools.IsPdf(f)).ToList())
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var task = OfficeConverter.ConvertAsync(source);
            if (!task.Wait(TimeSpan.FromSeconds(90))) { Console.WriteLine($"TAKILDI {Path.GetFileName(source)}"); return 2; }
            var (path, error) = task.Result;
            if (path is null) failed++;
            Console.WriteLine(path is null ? $"KALDI {Path.GetFileName(source)}: {error}"
                : $"GEÇTİ {Path.GetFileName(source)} → {Path.GetFileName(path)} ({new FileInfo(path).Length} bayt, {watch.ElapsedMilliseconds} ms)");
        }
        return failed;
    }
}
