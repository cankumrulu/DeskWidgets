using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;

// Sample only the changing pixels at the centre of the test window. No images saved.
internal static class FrameProbe
{
    [DllImport("user32")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32")] static extern IntPtr CreateDIBSection(IntPtr dc, int[] info, int usage, out IntPtr pixels, IntPtr section, int offset);
    [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32")] static extern bool BitBlt(IntPtr dest,int x,int y,int w,int h,IntPtr src,int sx,int sy,int rop);
    [DllImport("gdi32")] static extern bool GdiFlush();
    [DllImport("user32")] static extern int GetSystemMetrics(int index);
    [DllImport("dwmapi")] static extern int DwmFlush();

    internal static void Measure(Action<int> pump)
    {
        Console.WriteLine($"PID {Environment.ProcessId}");
        var worker = Task.Run(() =>
        {
            var screen = GetDC(0);
            var dc = CreateCompatibleDC(screen);
            var bmp = CreateDIBSection(screen, [40,256,16,2097153,0,0,0,0,0,0,0],0,out var pixels,0,0);
            var old = SelectObject(dc,bmp);
            var a = new int[4096];
            var b = new int[4096];
            int changes = 0, samples = 0;
            var timer = Stopwatch.StartNew();
            try
            {
                while (timer.Elapsed.TotalSeconds < 10)
                {
                    DwmFlush();
                    if (!BitBlt(dc,0,0,256,16,screen,GetSystemMetrics(0)/2-128,GetSystemMetrics(1)/2-8,0x00CC0020))
                        throw new Exception("Screen probe failed");
                    GdiFlush();
                    Marshal.Copy(pixels,a,0,a.Length);
                    if (samples++ > 0 && !a.AsSpan().SequenceEqual(b)) changes++;
                    (a,b) = (b,a);
                }
                var seconds = timer.Elapsed.TotalSeconds;
                Console.WriteLine($"Visible changes/s {changes/seconds:F1}, samples/s {samples/seconds:F1}");
            }
            finally
            {
                SelectObject(dc,old);
                DeleteObject(bmp);
                DeleteDC(dc);
                ReleaseDC(0,screen);
            }
        });
        while (!worker.IsCompleted) pump(100);
        worker.GetAwaiter().GetResult();
    }
}
