using System.Runtime.InteropServices;
using System.Text;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <summary>Explorer penceresinde ya da masaüstünde şu an seçili dosyalar.</summary>
public static class FileSelection
{
    /// <summary>
    /// Ön plandaki pencere bir Explorer penceresi ya da masaüstüyse seçili öğelerin yolları; değilse boş.
    /// Kabuk COM nesneleri kullanır: STA iş parçacığında çağır, arayüzü bekletme.
    /// </summary>
    public static List<string> Read(IntPtr foreground)
    {
        var paths = new List<string>();
        var className = ClassOf(foreground);
        try
        {
            if (className == "CabinetWClass")
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
                try
                {
                    foreach (dynamic window in shell.Windows())
                    {
                        if ((long)window.HWND != foreground.ToInt64()) continue;
                        foreach (dynamic item in window.Document.SelectedItems())
                            paths.Add((string)item.Path);
                        break;
                    }
                }
                finally
                {
                    Marshal.FinalReleaseComObject(shell);
                }
            }
            else if (className is "Progman" or "WorkerW")
            {
                paths.AddRange(DesktopIcons.SelectedPaths());
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            Logger.Error("Seçili dosyalar okunamadı", ex);
        }
        // "Bu bilgisayar" gibi dosya sistemi dışı öğeler önizlenmez.
        return paths.Where(p => File.Exists(p) || Directory.Exists(p)).ToList();
    }

    public static string ClassOf(IntPtr window)
    {
        var name = new StringBuilder(128);
        return GetClassName(window, name, name.Capacity) > 0 ? name.ToString() : "";
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, StringBuilder name, int max);
}
