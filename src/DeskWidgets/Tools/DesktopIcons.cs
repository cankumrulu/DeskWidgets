using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <summary>Masaüstü ikonlarının ekrandaki yerleri (fiziksel piksel). Yalnızca okur.</summary>
public static class DesktopIcons
{
    public static Dictionary<string, Point> Positions()
    {
        var positions = new Dictionary<string, Point>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var shellWindows = (IShellWindows)Activator.CreateInstance(
                Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"))!)!;
            object location = 0, root = 0;
            var desktop = (IServiceProvider)shellWindows.FindWindowSW(ref location, ref root, 8, out _, 1);
            var browserService = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837");
            var browserId = typeof(IShellBrowser).GUID;
            var browser = (IShellBrowser)desktop.QueryService(ref browserService, ref browserId);
            browser.QueryActiveShellView(out var view);
            var folderView = (IFolderView)view;

            var folderId = typeof(IShellFolder).GUID;
            folderView.GetFolder(ref folderId, out var folderObject);
            var folder = (IShellFolder)folderObject;
            folderView.ItemCount(2, out int count);
            for (int i = 0; i < count; i++)
            {
                folderView.Item(i, out var item);
                try
                {
                    var name = new StringBuilder(520);
                    var buffer = Marshal.AllocCoTaskMem(272); // STRRET
                    try
                    {
                        folder.GetDisplayNameOf(item, 0x8000, buffer);
                        StrRetToBuf(buffer, item, name, name.Capacity);
                    }
                    finally
                    {
                        Marshal.FreeCoTaskMem(buffer);
                    }
                    folderView.GetItemPosition(item, out var point);
                    positions[name.ToString()] = new Point(point.X, point.Y);
                }
                finally
                {
                    Marshal.FreeCoTaskMem(item);
                }
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or NullReferenceException)
        {
            Logger.Error("Masaüstü ikonlarının yeri okunamadı", ex);
        }
        return positions;
    }

    /// <summary>Masaüstünde seçili öğelerin tam yolları (dosya sistemi dışındakiler atlanır). STA iş parçacığından çağır.</summary>
    public static List<string> SelectedPaths()
    {
        var paths = new List<string>();
        try
        {
            var shellWindows = (IShellWindows)Activator.CreateInstance(
                Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"))!)!;
            object location = 0, root = 0;
            var desktop = (IServiceProvider)shellWindows.FindWindowSW(ref location, ref root, 8, out _, 1);
            var browserService = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837");
            var browserId = typeof(IShellBrowser).GUID;
            var browser = (IShellBrowser)desktop.QueryService(ref browserService, ref browserId);
            browser.QueryActiveShellView(out var view);
            var folderView = (IFolderView)view;

            var arrayId = typeof(IShellItemArray).GUID;
            IntPtr arrayPointer;
            try
            {
                folderView.Items(1 /* SVGIO_SELECTION */, ref arrayId, out arrayPointer);
            }
            catch (COMException ex) when (ex.HResult == unchecked((int)0x80070490))
            {
                return paths; // ERROR_NOT_FOUND: hiçbir öğe seçili değil; hata değil.
            }
            if (arrayPointer == IntPtr.Zero) return paths;
            var array = (IShellItemArray)Marshal.GetObjectForIUnknown(arrayPointer);
            Marshal.Release(arrayPointer);
            array.GetCount(out int count);
            for (int i = 0; i < count; i++)
            {
                array.GetItemAt(i, out var item);
                IntPtr name = IntPtr.Zero;
                if (item.GetDisplayName(0x80058000 /* SIGDN_FILESYSPATH */, out name) == 0 && name != IntPtr.Zero)
                {
                    paths.Add(Marshal.PtrToStringUni(name)!);
                    Marshal.FreeCoTaskMem(name);
                }
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or NullReferenceException)
        {
            Logger.Error("Masaüstü seçimi okunamadı", ex);
        }
        return paths;
    }

    [ComImport, Guid("B63EA76D-1F85-456F-A19C-48159EFA858B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemArray
    {
        void BindToHandler(IntPtr context, ref Guid handler, ref Guid iid, out IntPtr result);
        void GetPropertyStore(int flags, ref Guid iid, out IntPtr result);
        void GetPropertyDescriptionList(IntPtr key, ref Guid iid, out IntPtr result);
        void GetAttributes(int flags, int mask, out int attributes);
        void GetCount(out int count);
        void GetItemAt(int index, out IShellItem item);
        void EnumItems(out IntPtr items);
    }

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(IntPtr context, ref Guid handler, ref Guid iid, out IntPtr result);
        void GetParent(out IShellItem parent);
        [PreserveSig] int GetDisplayName(uint form, out IntPtr name);
        void GetAttributes(uint mask, out uint attributes);
        void Compare(IShellItem other, uint hint, out int order);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X, Y;
    }

    // Yalnızca kullanılan yöntemlere kadar bildirilir; sıra COM sırasıyla aynı olmalı.
    [ComImport, Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"), InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    private interface IShellWindows
    {
        [DispId(0x60020008)]
        [return: MarshalAs(UnmanagedType.IDispatch)]
        object FindWindowSW(ref object location, ref object root, int windowClass, out int handle, int options);
    }

    [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IServiceProvider
    {
        [return: MarshalAs(UnmanagedType.IUnknown)]
        object QueryService(ref Guid service, ref Guid iid);
    }

    [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellBrowser
    {
        void GetWindow(out IntPtr window);
        void ContextSensitiveHelp(bool enter);
        void InsertMenusSB(IntPtr menu, IntPtr widths);
        void SetMenuSB(IntPtr menu, IntPtr ole, IntPtr window);
        void RemoveMenusSB(IntPtr menu);
        void SetStatusTextSB(IntPtr text);
        void EnableModelessSB(bool enable);
        void TranslateAcceleratorSB(IntPtr message, short id);
        void BrowseObject(IntPtr item, int flags);
        void GetViewStateStream(int mode, out IntPtr stream);
        void GetControlWindow(int id, out IntPtr window);
        void SendControlMsg(int id, int message, IntPtr wParam, IntPtr lParam, out IntPtr result);
        void QueryActiveShellView([MarshalAs(UnmanagedType.IUnknown)] out object view);
    }

    [ComImport, Guid("CDE725B0-CCC9-4519-917E-325D72FAB4CE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFolderView
    {
        void GetCurrentViewMode(out int mode);
        void SetCurrentViewMode(int mode);
        void GetFolder(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object folder);
        void Item(int index, out IntPtr item);
        void ItemCount(int flags, out int count);
        void Items(int flags, ref Guid iid, out IntPtr items);
        void GetSelectionMarkedItem(out int index);
        void GetFocusedItem(out int index);
        void GetItemPosition(IntPtr item, out NativePoint point);
    }

    [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellFolder
    {
        void ParseDisplayName(IntPtr window, IntPtr context, IntPtr name, IntPtr eaten, IntPtr item, IntPtr attributes);
        void EnumObjects(IntPtr window, int flags, out IntPtr list);
        void BindToObject(IntPtr item, IntPtr context, ref Guid iid, out IntPtr result);
        void BindToStorage(IntPtr item, IntPtr context, ref Guid iid, out IntPtr result);
        void CompareIDs(IntPtr parameter, IntPtr first, IntPtr second);
        void CreateViewObject(IntPtr window, ref Guid iid, out IntPtr result);
        void GetAttributesOf(int count, IntPtr items, ref int attributes);
        void GetUIObjectOf(IntPtr window, int count, IntPtr items, ref Guid iid, IntPtr reserved, out IntPtr result);
        void GetDisplayNameOf(IntPtr item, int flags, IntPtr name);
    }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, EntryPoint = "StrRetToBufW")]
    private static extern int StrRetToBuf(IntPtr strret, IntPtr item, StringBuilder buffer, int size);
}
