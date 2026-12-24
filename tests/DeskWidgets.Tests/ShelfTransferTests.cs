using DeskWidgets.Tools;

internal static class ShelfTransferTests
{
    private sealed class Progress(Action<ShelfTransferProgress> report) : IProgress<ShelfTransferProgress>
    {
        public void Report(ShelfTransferProgress value) => report(value);
    }

    public static void Run(Action<string, bool, string> verify)
    {
        string root = Path.Combine(Path.GetTempPath(), "dw-shelf-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string source = Path.Combine(root, "source"), target = Path.Combine(root, "target");
            Directory.CreateDirectory(source);
            Directory.CreateDirectory(target);
            string a = Path.Combine(source, "a.txt");
            File.WriteAllText(a, "kaynak");
            File.WriteAllText(Path.Combine(target, "a.txt"), "önceden var");
            var result = Transfer(new[] { a }, target);
            verify("Raf: var olan hedefin üstüne yazılmaz", result.Failed == 0 && result.Completed == 1 &&
                File.ReadAllText(Path.Combine(target, "a.txt")) == "önceden var" &&
                File.ReadAllText(Path.Combine(target, "a (2).txt")) == "kaynak" && File.Exists(a), "");
            string folder = Path.Combine(source, "assets.v1");
            Directory.CreateDirectory(Path.Combine(folder, "empty"));
            Directory.CreateDirectory(Path.Combine(folder, "nested"));
            File.WriteAllText(Path.Combine(folder, "nested", "b.txt"), "içerik");
            Directory.CreateDirectory(Path.Combine(target, "assets.v1"));
            result = Transfer(new[] { folder, folder + Path.DirectorySeparatorChar, Path.Combine(folder, "nested", "b.txt") }, target);
            verify("Raf: klasör, boş alt klasör ve iç içe seçim korunur", result.Failed == 0 &&
                Directory.Exists(Path.Combine(target, "assets.v1 (2)", "empty")) &&
                File.ReadAllText(Path.Combine(target, "assets.v1 (2)", "nested", "b.txt")) == "içerik" &&
                !File.Exists(Path.Combine(target, "b.txt")), "");
            result = Transfer(new[] { folder }, Path.Combine(folder, "nested"));
            verify("Raf: kendi içine aktarım reddedilir", result.Failed == 1 &&
                !Directory.Exists(Path.Combine(folder, "nested", "assets.v1")), "");

            string moveFile = Path.Combine(source, "move.txt");
            File.WriteAllText(moveFile, "taşınacak");
            result = Transfer(new[] { moveFile }, target, move: true);
            verify("Raf: aynı diskte dosya taşıma tamamlanır", result.Failed == 0 &&
                !File.Exists(moveFile) && File.ReadAllText(Path.Combine(target, "move.txt")) == "taşınacak", "");
            string moveFolder = Path.Combine(source, "move-folder");
            Directory.CreateDirectory(Path.Combine(moveFolder, "empty"));
            File.WriteAllText(Path.Combine(moveFolder, "c.txt"), "klasör");
            result = Transfer(new[] { moveFolder, Path.Combine(moveFolder, "c.txt") }, target, move: true);
            verify("Raf: aynı diskte klasör taşıma tamamlanır", result.Failed == 0 &&
                !Directory.Exists(moveFolder) && Directory.Exists(Path.Combine(target, "move-folder", "empty")), "");

            string fallback = Path.Combine(source, "fallback.txt");
            File.WriteAllText(fallback, "diskler arası kopyalama yolu");
            ShelfTransfer.CopyFile(fallback, target, "fallback.txt", move: true, _ => { }, CancellationToken.None);
            verify("Raf: kopyalayarak taşımada kaynak hedef tamamlanınca kalkar", !File.Exists(fallback) &&
                File.ReadAllText(Path.Combine(target, "fallback.txt")) == "diskler arası kopyalama yolu", "");

            string large = Path.Combine(source, "large.bin");
            using (var stream = File.Create(large))
            {
                stream.Write(new byte[1024 * 1024]);
                stream.SetLength(16 * 1024 * 1024);
            }
            string cancelTarget = Path.Combine(root, "cancelled");
            Directory.CreateDirectory(cancelTarget);
            using (var cancellation = new CancellationTokenSource())
            {
                result = Transfer(new[] { large }, cancelTarget, cancellation: cancellation.Token,
                    report: value => { if (value.Bytes > 0) cancellation.Cancel(); });
                verify("Raf: kopyalama sırasında iptal yarım dosyayı temizler", result.Cancelled && result.Completed == 0 &&
                    Directory.GetFileSystemEntries(cancelTarget).Length == 0 && new FileInfo(large).Length == 16 * 1024 * 1024, "");
            }
            using (var cancellation = new CancellationTokenSource())
            {
                bool cancelled = false;
                try
                {
                    ShelfTransfer.CopyFile(large, cancelTarget, "large.bin", move: true,
                        _ => cancellation.Cancel(), cancellation.Token);
                }
                catch (OperationCanceledException) { cancelled = true; }
                verify("Raf: kopyalayarak taşımada iptal kaynak dosyayı korur", cancelled && File.Exists(large) &&
                    Directory.GetFileSystemEntries(cancelTarget).Length == 0, "");
            }

            string first = Path.Combine(source, "first.txt"), second = Path.Combine(source, "second.txt");
            File.WriteAllText(first, "bir");
            File.WriteAllText(second, "iki");
            using (var cancellation = new CancellationTokenSource())
            {
                result = Transfer(new[] { first, second }, cancelTarget, cancellation: cancellation.Token,
                    report: value => { if (value.Processed == 1) cancellation.Cancel(); });
                verify("Raf: iptal tamamlanan dosyayı korur ve sıradakini başlatmaz", result.Cancelled &&
                    result.Completed == 1 && File.Exists(Path.Combine(cancelTarget, "first.txt")) &&
                    !File.Exists(Path.Combine(cancelTarget, "second.txt")) && File.Exists(first) && File.Exists(second), "");
            }
            result = Transfer(new[] { Path.Combine(source, "missing.txt"), second }, target);
            verify("Raf: bir dosya hatası kalan aktarımı engellemez", result.Failed == 1 && result.Completed == 1 &&
                File.Exists(Path.Combine(target, "second.txt")), "");
            using (var locked = new FileStream(a, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                result = Transfer(new[] { a }, cancelTarget);
                verify("Raf: kilitli kaynakta yarım hedef bırakılmaz", result.Failed == 1 &&
                    !File.Exists(Path.Combine(cancelTarget, "a.txt")) && File.Exists(a), "");
            }
            string concurrent = Path.Combine(root, "concurrent");
            Directory.CreateDirectory(concurrent);
            var tasks = new[] { ShelfTransfer.RunAsync(new[] { a }, concurrent, false, new Progress(_ => { }), CancellationToken.None),
                ShelfTransfer.RunAsync(new[] { a }, concurrent, false, new Progress(_ => { }), CancellationToken.None) };
            Task.WaitAll(tasks);
            verify("Raf: eşzamanlı hedef çakışmasında iki kopya korunur", tasks.All(task => task.Result.Failed == 0) &&
                Directory.GetFiles(concurrent).Length == 2 && Directory.GetFiles(concurrent).All(file => File.ReadAllText(file) == "kaynak"), "");
            string deep = source;
            for (int i = 0; i < 5; i++) deep = Path.Combine(deep, new string('a', 48) + i);
            Directory.CreateDirectory(deep);
            string longPath = Path.Combine(deep, "uzun-yol.txt");
            File.WriteAllText(longPath, "uzun dosya yolu");
            string longDestination = Path.Combine(deep, "hedef");
            Directory.CreateDirectory(longDestination);
            result = Transfer(new[] { longPath }, longDestination);
            verify("Raf: 260 karakteri aşan dosya yolları aktarılır", longPath.Length > 260 && result.Failed == 0 &&
                File.ReadAllText(Path.Combine(longDestination, "uzun-yol.txt")) == "uzun dosya yolu", "");
            verify("Raf: geçici aktarım dosyası kalmaz",
                Directory.GetFiles(root, "*.partial", SearchOption.AllDirectories).Length == 0, "");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static ShelfTransferResult Transfer(string[] sources, string destination, bool move = false,
        CancellationToken cancellation = default, Action<ShelfTransferProgress>? report = null) =>
        ShelfTransfer.RunAsync(sources, destination, move, new Progress(report ?? (_ => { })), cancellation).GetAwaiter().GetResult();
}
