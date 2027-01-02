using DeskWidgets.Tools;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

internal static class WindowArrangerTests
{
    public static void Run(Action<string, bool, string> check)
    {
        void Test(string title, bool pass, string detail = "") => check("Pencere düzeni: " + title, pass, detail);
        var area = new Drawing.Rectangle(0, 0, 1921, 1033);
        var quarters = new[] { WindowPlace.TopLeft, WindowPlace.TopRight, WindowPlace.BottomLeft, WindowPlace.BottomRight }
            .Select(p => WindowArranger.Target(area, p)).ToArray();
        Test("köşeler boşluksuz kaplar", quarters.Sum(q => q.Width * q.Height) == area.Width * area.Height &&
            !quarters.Any(a => quarters.Any(b => a != b && a.IntersectsWith(b))));
        Test("yarımlar tek sayılı genişliği doldurur", WindowArranger.Target(area, WindowPlace.LeftHalf).Right ==
            WindowArranger.Target(area, WindowPlace.RightHalf).Left && WindowArranger.Target(area, WindowPlace.RightHalf).Right == area.Right);
        Test("sabit boyutlu pencere köşeye taşınır", WindowArranger.Keep(area, WindowPlace.BottomRight, new(300, 200)) == new Drawing.Rectangle(1621, 833, 300, 200));
        var moved = WindowArranger.Map(new(960, 0, 960, 540), new(0, 0, 1920, 1080), new(-1280, 0, 1280, 720));
        Test("sonraki ekranda oran korunur", moved == new Drawing.Rectangle(-640, 0, 640, 360), moved.ToString());
        check("Masaüstü: çift tıklama süresi ve mesafesi", DeskWidgets.Core.DesktopKeeper.IsDoubleClick(200, 1, -2, 500, 4, 4) &&
            !DeskWidgets.Core.DesktopKeeper.IsDoubleClick(600, 0, 0, 500, 4, 4) && !DeskWidgets.Core.DesktopKeeper.IsDoubleClick(100, 30, 0, 500, 4, 4), "");
        check("Odak: üst çubukta yalnızca saat, pil ve ses kalır", new[] { "clock", "battery", "volume" }.All(DeskWidgets.Core.FocusMode.Keeps) &&
            !new[] { "media", "claude", "weather", "load" }.Any(DeskWidgets.Core.FocusMode.Keeps), "");
    }

    /// <summary>Gerçek bir pencereyi Windows üzerinde yerleştirip görünen çerçevesini ölçer.</summary>
    public static int Live()
    {
        using var form = new Forms.Form { Text = "DeskWidgets yerleştirme denemesi", Width = 700, Height = 500 };
        form.Show();
        int failed = 0;
        foreach (WindowPlace place in Enum.GetValues<WindowPlace>())
        {
            WindowArranger.Place(form.Handle, place);
            Forms.Application.DoEvents();
            Thread.Sleep(250);
            DwmGetWindowAttribute(form.Handle, 9, out var r, 16);
            var want = WindowArranger.Target(Forms.Screen.FromHandle(form.Handle).WorkingArea, place);
            bool ok = Math.Abs(r.Left - want.Left) <= 1 && Math.Abs(r.Top - want.Top) <= 1 &&
                Math.Abs(r.Right - want.Right) <= 1 && Math.Abs(r.Bottom - want.Bottom) <= 1;
            if (!ok) failed++;
            Console.WriteLine($"{(ok ? "GEÇTİ" : "KALDI")} {place}: {r.Left},{r.Top},{r.Right},{r.Bottom}");
        }
        return failed;
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct Frame { public int Left, Top, Right, Bottom; }
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out Frame value, int size);
}
