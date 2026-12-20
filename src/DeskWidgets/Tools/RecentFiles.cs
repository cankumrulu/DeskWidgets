using System.Runtime.InteropServices;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <summary>
/// Windows'un "son kullanılanlar" kısayollarından en yeni dosyalar. Yalnızca okunur, hiçbir yere kaydedilmez.
/// Windows'ta son öğeler kapalıysa liste boş kalır.
/// </summary>
public static class RecentFiles
{
    public static Task<IReadOnlyList<string>> GetAsync(int count)
    {
        var completion = new TaskCompletionSource<IReadOnlyList<string>>();
        // Kabuk COM nesneleri STA iş parçacığı ister; disk okuması arayüzü de bekletmesin.
        var thread = new Thread(() =>
        {
            IReadOnlyList<string> files = Array.Empty<string>();
            try
            {
                var links = new DirectoryInfo(Environment.GetFolderPath(Environment.SpecialFolder.Recent))
                    .EnumerateFiles("*.lnk").OrderByDescending(f => f.LastWriteTime).Take(60);
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
                files = Pick(links.Select(link => (string)shell.CreateShortcut(link.FullName).TargetPath), File.Exists, count);
                Marshal.FinalReleaseComObject(shell);
            }
            catch (Exception ex)
            {
                Logger.Error("Son dosyalar okunamadı", ex);
            }
            completion.SetResult(files);
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task;
    }

    /// <summary>
    /// Sırayı koruyarak var olan, yinelenmeyen en fazla <paramref name="count"/> dosya.
    /// Ağ yolları atlanır: ulaşılamayan bir paylaşım paneli bekletmesin.
    /// </summary>
    public static IReadOnlyList<string> Pick(IEnumerable<string> targets, Func<string, bool> exists, int count) =>
        targets.Where(t => !string.IsNullOrEmpty(t) && !t.StartsWith(@"\\", StringComparison.Ordinal))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(exists)
            .Take(count)
            .ToList();
}
