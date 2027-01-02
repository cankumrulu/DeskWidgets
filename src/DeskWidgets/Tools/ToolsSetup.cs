namespace DeskWidgets.Tools;

/// <summary>
/// Kurulum programı indirme araçlarını uygulamanın kendisine kurdurur; böylece adresler ve sağlama
/// denetimi tek yerde kalır. İlerleme "paket|yüzde" satırları olarak yazılır.
/// </summary>
internal static class ToolsSetup
{
    public const string Argument = "--install-tools";

    public static int Run()
    {
        try
        {
            Downloader.InstallAsync(new Lines(), CancellationToken.None).GetAwaiter().GetResult();
            return 0;
        }
        catch (Exception ex)
        {
            Core.Logger.Error("Araçlar kurulamadı", ex);
            return 1;
        }
    }

    // Progress<T> satırları iş parçacığı havuzundan karışık sırayla yazabilirdi.
    private sealed class Lines : IProgress<(string Text, double Percent)>
    {
        public void Report((string Text, double Percent) value) =>
            Console.WriteLine($"{value.Text.Split(' ')[0]}|{value.Percent:0}");
    }
}
