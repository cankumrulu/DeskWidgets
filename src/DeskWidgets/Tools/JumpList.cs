using System.Runtime.InteropServices;
using System.Text;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <summary>
/// Bir uygulamanın Windows atlama listesindeki son dosyaları. Yalnızca okunur, hiçbir yere kaydedilmez.
/// Listesini kendi tutan uygulamalarda (ör. tarayıcılar) ve Windows'ta son öğeler kapalıyken boş döner.
/// </summary>
public static class JumpList
{
    /// <param name="appId">Uygulama listesindeki kimlik (AppUserModelID).</param>
    public static IReadOnlyList<string> Get(string appId, int count)
    {
        object? lists = null;
        object? items = null;
        try
        {
            lists = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("86bec222-30f2-47e0-9f25-60d11cd75c28"))!)!;
            var documents = (IApplicationDocumentLists)lists;
            if (documents.SetAppID(appId) != 0) return Array.Empty<string>();
            var arrayId = typeof(IObjectArray).GUID;
            const int recent = 0;
            // Silinmiş dosyalar ayıklanacağı için istenenden fazlası alınır.
            if (documents.GetList(recent, (uint)count * 3, ref arrayId, out items) != 0 || items is not IObjectArray array) return Array.Empty<string>();

            array.GetCount(out uint total);
            var paths = new List<string>();
            var unknown = new Guid("00000000-0000-0000-C000-000000000046");
            for (uint i = 0; i < total; i++)
            {
                if (array.GetAt(i, ref unknown, out var item) != 0) continue;
                if (PathOf(item) is { } path) paths.Add(path);
                Marshal.ReleaseComObject(item);
            }
            return RecentFiles.Pick(paths, p => File.Exists(p) || Directory.Exists(p), count);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or ArgumentException)
        {
            Logger.Error("Atlama listesi okunamadı", ex);
            return Array.Empty<string>();
        }
        finally
        {
            if (items is not null) Marshal.ReleaseComObject(items);
            if (lists is not null) Marshal.ReleaseComObject(lists);
        }
    }

    private static string? PathOf(object item)
    {
        if (item is IShellItem file)
        {
            const uint fileSystemPath = 0x80058000;
            if (file.GetDisplayName(fileSystemPath, out var text) != 0) return null;
            var path = Marshal.PtrToStringUni(text);
            Marshal.FreeCoTaskMem(text);
            return path;
        }
        if (item is IShellLinkW link)
        {
            var path = new StringBuilder(1024);
            return link.GetPath(path, path.Capacity, IntPtr.Zero, 0) == 0 && path.Length > 0 ? path.ToString() : null;
        }
        return null;
    }

    [ComImport, Guid("3c594f9f-9f30-47a1-979a-c9e83d3d0a06"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IApplicationDocumentLists
    {
        [PreserveSig] int SetAppID([MarshalAs(UnmanagedType.LPWStr)] string appId);
        [PreserveSig] int GetList(int type, uint count, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object items);
    }

    [ComImport, Guid("92ca9dcd-5622-4bba-a805-5e9f541bd8c9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IObjectArray
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object item);
    }

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        [PreserveSig] int BindToHandler(IntPtr context, ref Guid handler, ref Guid iid, out IntPtr result);
        [PreserveSig] int GetParent(out IntPtr parent);
        [PreserveSig] int GetDisplayName(uint form, out IntPtr name);
    }

    [ComImport, Guid("000214f9-0000-0000-c000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        [PreserveSig] int GetPath([MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int length, IntPtr findData, uint flags);
    }
}
