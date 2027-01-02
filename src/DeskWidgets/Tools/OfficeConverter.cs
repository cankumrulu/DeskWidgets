using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <summary>
/// Belgeleri bilgisayardaki Microsoft Office ile dönüştürür: Word / Excel / PowerPoint → PDF, PDF → Word.
/// Kaynak salt okunur açılır, makrolar çalıştırılmaz, var olan dosyanın üzerine yazılmaz.
/// </summary>
public static class OfficeConverter
{
    private enum App { Word, Excel, PowerPoint }

    private static readonly string[] WordTypes = { ".docx", ".doc", ".docm", ".rtf", ".odt" };
    private static readonly string[] ExcelTypes = { ".xlsx", ".xls", ".xlsm", ".ods", ".csv" };
    private static readonly string[] SlideTypes = { ".pptx", ".ppt", ".pptm", ".odp" };

    private static App? Owner(string path)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        return WordTypes.Contains(extension) ? App.Word : ExcelTypes.Contains(extension) ? App.Excel
            : SlideTypes.Contains(extension) ? App.PowerPoint : null;
    }

    /// <summary>PDF yapılabilecek bir Office belgesi mi.</summary>
    public static bool IsDocument(string path) => File.Exists(path) && Owner(path) is not null
        // Office'in açık belge için bıraktığı kilit dosyaları belge değildir.
        && !Path.GetFileName(path).StartsWith("~$", StringComparison.Ordinal);

    /// <summary>Kaynağın yanında oluşturulacak yeni dosyanın yolu.</summary>
    internal static string Target(string source) => FileConverter.UniquePath(Path.ChangeExtension(source, PdfTools.IsPdf(source) ? ".docx" : ".pdf"));

    /// <summary>Belgeyi PDF'e, PDF'i Word belgesine çevirir. Başarısızsa Path null, Error açıklamadır.</summary>
    public static Task<(string? Path, string? Error)> ConvertAsync(string source)
    {
        var done = new TaskCompletionSource<(string?, string?)>(TaskCreationOptions.RunContinuationsAsynchronously);
        // Office nesneleri tek iş parçacıklı (STA) bir bağlam ister.
        var thread = new Thread(() => done.SetResult(Convert(source))) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    private static (string?, string?) Convert(string source)
    {
        bool fromPdf = PdfTools.IsPdf(source);
        var kind = fromPdf ? App.Word : Owner(source);
        if (kind is null || !File.Exists(source)) return (null, L.T("Bu dosya türü dönüştürülemiyor."));
        var type = Type.GetTypeFromProgID($"{kind}.Application");
        if (type is null)
            return LibreOffice() is { } soffice ? ConvertWithLibreOffice(soffice, source, fromPdf)
                : (null, L.F($"Bu dönüştürme için Microsoft {kind} ya da LibreOffice kurulu olmalı."));

        string target = Target(source);
        dynamic? app = null;
        dynamic? document = null;
        try
        {
            app = Activator.CreateInstance(type)!;
            app.AutomationSecurity = 3; // Belgedeki makrolar çalışmasın.
            // Parolalı belge soru sormak yerine hata versin diye anlamsız bir parola verilir.
            const string NoPassword = "-";
            switch (kind)
            {
                case App.Word:
                    app.DisplayAlerts = 0;
                    document = app.Documents.Open(source, false, true, false, NoPassword);
                    if (fromPdf) document.SaveAs2(target, 16); // wdFormatDocumentDefault
                    else document.ExportAsFixedFormat(target, 17); // wdExportFormatPDF
                    break;
                case App.Excel:
                    app.DisplayAlerts = false;
                    document = app.Workbooks.Open(source, 0, true, Type.Missing, NoPassword);
                    document.ExportAsFixedFormat(0, target); // xlTypePDF
                    break;
                default:
                    document = app.Presentations.Open(source, -1, 0, 0); // salt okunur, penceresiz
                    document.SaveAs(target, 32); // ppSaveAsPDF
                    break;
            }
            return File.Exists(target) ? (target, null) : (null, L.T("Yeni dosya yazılamadı."));
        }
        catch (Exception ex)
        {
            Logger.Error($"Belge dönüştürülemedi ({kind})", ex);
            return (null, L.T("Belge açılamadı. Parolalı ya da bozuk olabilir."));
        }
        finally
        {
            try
            {
                if (kind == App.PowerPoint) document?.Close();
                else document?.Close(false);
                // PowerPoint tek örnek çalışır: kullanıcının açık sunusu varsa kapatılmaz.
                int open = app is null ? 0 : kind switch
                {
                    App.Word => (int)app.Documents.Count,
                    App.Excel => (int)app.Workbooks.Count,
                    _ => (int)app.Presentations.Count,
                };
                if (app is not null && open == 0) app.Quit();
            }
            catch (Exception ex) { Logger.Error("Office kapatılamadı", ex); }
            if (document is not null) System.Runtime.InteropServices.Marshal.FinalReleaseComObject(document);
            if (app is not null) System.Runtime.InteropServices.Marshal.FinalReleaseComObject(app);
        }
    }

    /// <summary>Office yoksa kullanılan ücretsiz seçenek; kurulu değilse null.</summary>
    private static string? LibreOffice() => new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 }
        .Select(folder => Path.Combine(Environment.GetFolderPath(folder), "LibreOffice", "program", "soffice.exe"))
        .FirstOrDefault(File.Exists);

    private static (string?, string?) ConvertWithLibreOffice(string soffice, string source, bool fromPdf)
    {
        // Çıktı adını kendisi seçtiği için boş bir klasöre yazdırılır, sonra boş bir ada taşınır.
        var work = Directory.CreateTempSubdirectory("dw-office-").FullName;
        try
        {
            var info = new System.Diagnostics.ProcessStartInfo(soffice) { CreateNoWindow = true, UseShellExecute = false };
            info.ArgumentList.Add("--headless");
            if (fromPdf) info.ArgumentList.Add("--infilter=writer_pdf_import");
            foreach (var argument in new[] { "--convert-to", fromPdf ? "docx" : "pdf", "--outdir", work, source })
                info.ArgumentList.Add(argument);
            using var process = System.Diagnostics.Process.Start(info)!;
            if (!process.WaitForExit(180_000)) { process.Kill(entireProcessTree: true); return (null, L.T("Yeni dosya yazılamadı.")); }
            var made = Directory.GetFiles(work).FirstOrDefault();
            if (made is null) return (null, L.T("Belge açılamadı. Parolalı ya da bozuk olabilir."));
            var target = Target(source);
            File.Move(made, target);
            return (target, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Logger.Error("LibreOffice ile dönüştürülemedi", ex);
            return (null, L.T("Yeni dosya yazılamadı."));
        }
        finally
        {
            try { Directory.Delete(work, recursive: true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Dosyaları sırayla çevirir, sonucu bildirimle söyler ve oluşan dosyaları döndürür.</summary>
    public static async Task<List<string>> ConvertWithToastAsync(IReadOnlyList<string> sources)
    {
        ToastWindow.Show(L.T("Dönüştürülüyor…"), L.T("Arka planda çalışıyor; birkaç saniye sürebilir."));
        var made = new List<string>();
        string? error = null;
        foreach (var source in sources)
        {
            var (path, problem) = await ConvertAsync(source);
            if (path is not null) made.Add(path);
            else error = problem;
        }
        FileConverter.ReportConverted(made, error);
        return made;
    }
}
