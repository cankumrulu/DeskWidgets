using DeskWidgets.Core;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace DeskWidgets.Tools;

/// <summary>PDF birleştirme ve sayfalara bölme (PDFsharp). Çıktı her zaman yenidir; kaynaklara dokunulmaz.</summary>
public static class PdfTools
{
    public static bool IsPdf(string path) => File.Exists(path) && Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase);

    /// <summary>Sayfa sayısı; dosya okunamıyorsa (bozuk, parolalı) 0.</summary>
    public static int PageCount(string source)
    {
        try
        {
            using var document = PdfReader.Open(source, PdfDocumentOpenMode.Import);
            return document.PageCount;
        }
        catch (Exception ex)
        {
            Logger.Error("PDF okunamadı: " + source, ex);
            return 0;
        }
    }

    /// <summary>
    /// Verilen sırayla tek PDF yapar; yeni dosya ilk kaynağın yanında olur.
    /// Kaynaklardan biri okunamazsa eksik sayfalı bir dosya üretmek yerine null döner.
    /// </summary>
    public static string? Merge(IReadOnlyList<string> sources)
    {
        if (sources.Count < 2) return null;
        try
        {
            using var output = new PdfDocument();
            foreach (var source in sources)
            {
                using var input = PdfReader.Open(source, PdfDocumentOpenMode.Import);
                for (int i = 0; i < input.PageCount; i++) output.AddPage(input.Pages[i]);
            }
            var path = FileConverter.UniquePath(Path.Combine(Path.GetDirectoryName(sources[0]) ?? "", "Birleştirilmiş.pdf"));
            Save(output, path);
            return path;
        }
        catch (Exception ex) // PDFsharp bozuk dosyalarda çok çeşitli hatalar verir.
        {
            Logger.Error("PDF birleştirilemedi", ex);
            return null;
        }
    }

    /// <summary>Her sayfayı ayrı PDF yapıp yeni bir klasöre koyar; klasörün yolunu döndürür. Tek sayfalıkta ve hatada null.</summary>
    public static string? Split(string source)
    {
        var folder = Path.GetDirectoryName(source) ?? "";
        var name = Path.GetFileNameWithoutExtension(source);
        // Yarım kalan bölme görünmesin: önce geçici klasöre yazılır.
        var temp = Path.Combine(folder, $".dw-{Guid.NewGuid():N}");
        try
        {
            using var input = PdfReader.Open(source, PdfDocumentOpenMode.Import);
            if (input.PageCount < 2) return null;
            Directory.CreateDirectory(temp);
            int digits = input.PageCount.ToString().Length;
            for (int i = 0; i < input.PageCount; i++)
            {
                using var page = new PdfDocument();
                page.AddPage(input.Pages[i]);
                Save(page, Path.Combine(temp, $"{name} - sayfa {(i + 1).ToString().PadLeft(digits, '0')}.pdf"));
            }
            var target = FileConverter.UniquePath(Path.Combine(folder, name + " (sayfalar)"));
            Directory.Move(temp, target);
            return target;
        }
        catch (Exception ex)
        {
            Logger.Error("PDF bölünemedi: " + source, ex);
            return null;
        }
        finally
        {
            try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } // Yalnızca az önce bizim açtığımız klasör.
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Sonuç bildirimiyle birleştirir; oluşan dosyayı verir.</summary>
    public static async Task<List<string>> MergeWithToastAsync(IReadOnlyList<string> sources)
    {
        var made = await Task.Run(() => Merge(sources));
        ToastWindow.Show(made is null ? L.T("PDF birleştirilemedi") : L.T("PDF birleştirildi"),
            made is null ? L.T("Dosyalardan biri okunamadı (bozuk ya da parolalı olabilir).") : L.F($"{Path.GetFileName(made)}  ·  {sources.Count} dosya (kaynaklar değişmedi)."));
        return made is null ? new() : new() { made };
    }

    /// <summary>Sonuç bildirimiyle böler; oluşan klasörü verir.</summary>
    public static async Task<List<string>> SplitWithToastAsync(string source)
    {
        var (made, pages) = await Task.Run(() => { var count = PageCount(source); return (count > 1 ? Split(source) : null, count); });
        ToastWindow.Show(made is null ? L.T("PDF bölünmedi") : L.T("PDF sayfalara bölündü"),
            made is not null ? L.F($"{pages} sayfa, \"{Path.GetFileName(made)}\" klasöründe.")
            : pages == 1 ? L.T("Bu dosya zaten tek sayfa.") : L.T("Dosya okunamadı ya da yeni klasör yazılamadı."));
        return made is null ? new() : new() { made };
    }

    private static void Save(PdfDocument document, string path)
    {
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write); // Var olanın üzerine asla yazmaz.
        document.Save(file, false);
    }
}
