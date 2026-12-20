using System.Runtime.InteropServices;

namespace DeskWidgets.Core;

/// <param name="Target">Kısayolun gösterdiği dosya; Mağaza uygulamalarında boş.</param>
public sealed record InstalledApp(string Name, string Id, string Target = "");

/// <summary>Başlat menüsündeki tüm uygulamalar (Mağaza uygulamaları dahil), Windows'un AppsFolder'ından.</summary>
public static class AppIndex
{
    private static Task<IReadOnlyList<InstalledApp>>? _load;

    public static Task<IReadOnlyList<InstalledApp>> GetAsync() => _load ??= Load();

    private static Task<IReadOnlyList<InstalledApp>> Load()
    {
        var completion = new TaskCompletionSource<IReadOnlyList<InstalledApp>>();
        // Kabuk COM nesneleri STA iş parçacığı ister; arayüzü de bekletmeyelim.
        var thread = new Thread(() =>
        {
            var apps = new List<InstalledApp>();
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
                foreach (dynamic item in shell.NameSpace("shell:AppsFolder").Items())
                    apps.Add(new InstalledApp(AppNames.Clean((string)item.Name), (string)item.Path, item.ExtendedProperty("System.Link.TargetParsingPath") as string ?? ""));
                Marshal.FinalReleaseComObject(shell);
            }
            catch (Exception ex)
            {
                Logger.Error("Uygulama listesi okunamadı", ex);
            }
            completion.SetResult(apps);
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task;
    }
}
